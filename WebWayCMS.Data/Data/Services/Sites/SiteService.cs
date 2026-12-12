using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <inheritdoc cref="ISiteService"/>
public sealed class SiteService : ISiteService
{
    internal const string GeneratedSiteName = "Default site";

    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<SiteService>();
    private readonly CmsDbContext _context;
    private readonly ISiteRegistry _registry;

    public SiteService(CmsDbContext context, ISiteRegistry registry)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public async Task<IReadOnlyList<SiteInfo>> ListAsync(CancellationToken ct = default)
    {
        var sites = await _context.Set<SiteDTO>()
            .AsNoTracking()
            .Include(s => s.Hostnames)
            .OrderByDescending(s => s.IsDefault)
            .ThenBy(s => s.Name)
            .ToListAsync(ct);
        return sites.Select(ToInfo).ToList();
    }

    public async Task<SiteInfo?> GetAsync(Guid siteId, CancellationToken ct = default)
    {
        var site = await _context.Set<SiteDTO>()
            .AsNoTracking()
            .Include(s => s.Hostnames)
            .FirstOrDefaultAsync(s => s.Id == siteId, ct);
        return site == null ? null : ToInfo(site);
    }

    public async Task<Guid> EnsureDefaultSiteAsync(IReadOnlyList<SiteDefinition> declared, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(declared);

        var declaration = declared.FirstOrDefault(d => d.Id != Guid.Empty);
        foreach (var other in declared.Where(d => d.Id != Guid.Empty && d.Id != declaration!.Id).DistinctBy(d => d.Id))
            _logger.Warning("Content seed '{Source}' declares site {SiteId}, but '{FirstSource}' already declared site {DefaultSiteId}; only one site is supported yet, so it is ignored.",
                other.Source, other.Id, declaration!.Source, declaration.Id);

        var site = await TrackedSiteAsync(s => s.IsDefault, ct)
                   ?? await CreateDefaultSiteAsync(declaration, ct);

        if (declaration != null && site.Id == declaration.Id)
            await SyncAsync(site, declaration, ct);
        else if (declaration != null)
            _logger.Warning("Content seed '{Source}' declares site {DeclaredSiteId}, but the database's default site is {SiteId}; a site's id never changes, so the declaration is ignored.",
                declaration.Source, declaration.Id, site.Id);

        _registry.SetDefaultSite(site.Id);
        return site.Id;
    }

    public async Task<bool> SetDefaultPageLayoutAsync(Guid siteId, Guid? pageLayoutNodeId, CancellationToken ct = default)
    {
        var site = await _context.Set<SiteDTO>().FirstOrDefaultAsync(s => s.Id == siteId, ct);
        if (site == null)
            return false;

        if (site.DefaultPageLayoutNodeId != pageLayoutNodeId)
        {
            site.DefaultPageLayoutNodeId = pageLayoutNodeId;
            await _context.SaveChangesAsync(ct);
            _logger.Information("Site {SiteId}'s default page layout is now {PageLayoutNodeId}.", siteId, pageLayoutNodeId);
        }

        return true;
    }

    public async Task<IReadOnlyList<Guid>> GetSitesUsingDefaultPageLayoutAsync(Guid pageLayoutNodeId, CancellationToken ct = default)
        => await _context.Set<SiteDTO>()
            .AsNoTracking()
            .Where(s => s.DefaultPageLayoutNodeId == pageLayoutNodeId)
            .Select(s => s.Id)
            .ToListAsync(ct);

    private async Task<SiteDTO> CreateDefaultSiteAsync(SiteDefinition? declaration, CancellationToken ct)
    {
        // A declared site that already exists but is not the default (another site was made default, then
        // demoted) becomes the default again rather than colliding on its key.
        if (declaration != null && await TrackedSiteAsync(s => s.Id == declaration.Id, ct) is { } declaredSite)
        {
            declaredSite.IsDefault = true;
            return await SaveOrReadWinnerAsync(declaredSite, ct);
        }

        var site = new SiteDTO
        {
            Id = declaration?.Id ?? Guid.NewGuid(),
            Name = string.IsNullOrWhiteSpace(declaration?.Name) ? GeneratedSiteName : declaration.Name.Trim(),
            IsDefault = true,
            CreatedUtc = DateTime.UtcNow
        };
        _context.Set<SiteDTO>().Add(site);
        var saved = await SaveOrReadWinnerAsync(site, ct);
        if (ReferenceEquals(saved, site))
            _logger.Information(declaration == null
                ? "Created the default site {SiteId} ({SiteName})."
                : "Created the default site {SiteId} ({SiteName}) declared by the content seed.", site.Id, site.Name);
        return saved;
    }

    /// <summary>
    /// Saves <paramref name="site"/> as the default site. When another host saved one first (the default-site
    /// index or the key refuses this one: <see cref="DbUpdateException"/> on the database, an exception from the
    /// InMemory store or change tracker), the change is abandoned and the winner is returned.
    /// </summary>
    private async Task<SiteDTO> SaveOrReadWinnerAsync(SiteDTO site, CancellationToken ct)
    {
        try
        {
            await _context.SaveChangesAsync(ct);
            return site;
        }
        catch (Exception ex) when (ex is DbUpdateException or ArgumentException or InvalidOperationException)
        {
            _context.ChangeTracker.Clear();
            return await TrackedSiteAsync(s => s.IsDefault, ct)
                   ?? throw new InvalidOperationException("The default site could not be created.", ex);
        }
    }

    /// <summary>Gives the default site the declaration's name and host names, when they differ.</summary>
    private async Task SyncAsync(SiteDTO site, SiteDefinition declaration, CancellationToken ct)
    {
        var changed = false;
        if (!string.IsNullOrWhiteSpace(declaration.Name) && site.Name != declaration.Name.Trim())
        {
            site.Name = declaration.Name.Trim();
            changed = true;
        }

        var hostnames = await AvailableHostnamesAsync(site.Id, declaration, ct);
        var current = site.Hostnames.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname, StringComparer.Ordinal).Select(h => h.Hostname);
        if (!current.SequenceEqual(hostnames))
        {
            // Added explicitly: a row with its key already set, reached only through the navigation, would be taken
            // for an existing one.
            _context.Set<SiteHostnameDTO>().RemoveRange(site.Hostnames);
            _context.Set<SiteHostnameDTO>().AddRange(hostnames
                .Select((h, i) => new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = site.Id, Hostname = h, IsPrimary = i == 0 }));
            changed = true;
        }

        if (changed)
            await _context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// The declaration's host names, normalized (trimmed, lowercase, distinct), primary first then by name, without
    /// invalid ones and ones another site holds (each logged).
    /// </summary>
    private async Task<List<string>> AvailableHostnamesAsync(Guid siteId, SiteDefinition declaration, CancellationToken ct)
    {
        var normalized = new List<string>();
        foreach (var raw in declaration.Hostnames)
        {
            if (SiteHostnames.Normalize(raw) is { } hostname)
            {
                if (!normalized.Contains(hostname))
                    normalized.Add(hostname);
            }
            else
            {
                _logger.Warning("Content seed '{Source}' declares an invalid host name '{Hostname}' for site {SiteId}; it is ignored.", declaration.Source, raw, siteId);
            }
        }

        var taken = await _context.Set<SiteHostnameDTO>()
            .AsNoTracking()
            .Where(h => h.SiteId != siteId && normalized.Contains(h.Hostname))
            .Select(h => h.Hostname)
            .ToListAsync(ct);
        foreach (var hostname in taken)
            _logger.Warning("Host name '{Hostname}' declared for site {SiteId} belongs to another site; it is ignored.", hostname, siteId);

        var available = normalized.Except(taken).ToList();
        return available.Take(1).Concat(available.Skip(1).Order(StringComparer.Ordinal)).ToList();
    }

    private Task<SiteDTO?> TrackedSiteAsync(System.Linq.Expressions.Expression<Func<SiteDTO, bool>> predicate, CancellationToken ct)
        => _context.Set<SiteDTO>().Include(s => s.Hostnames).FirstOrDefaultAsync(predicate, ct);

    private static SiteInfo ToInfo(SiteDTO site)
        => new(site.Id, site.Name, site.IsDefault,
               site.Hostnames.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname, StringComparer.Ordinal).Select(h => h.Hostname).ToList(),
               site.DefaultPageLayoutNodeId);
}
