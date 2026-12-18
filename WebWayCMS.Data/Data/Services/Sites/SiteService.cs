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
            .Include(s => s.Cultures)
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
            .Include(s => s.Cultures)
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
        {
            await SyncAsync(site, declaration, ct);
            await SyncCulturesAsync(site, declaration.Cultures, ct);
        }
        else if (declaration != null)
            _logger.Warning("Content seed '{Source}' declares site {DeclaredSiteId}, but the database's default site is {SiteId}; a site's id never changes, so the declaration is ignored.",
                declaration.Source, declaration.Id, site.Id);

        _registry.SetDefaultSite(site.Id);
        _registry.SetCultures(await LoadCulturesAsync(site.Id, ct));
        return site.Id;
    }

    private async Task<IReadOnlyList<SiteCultureInfo>> LoadCulturesAsync(Guid siteId, CancellationToken ct)
        => (await _context.Set<SiteCultureDTO>()
                .AsNoTracking()
                .Where(c => c.SiteId == siteId)
                .OrderByDescending(c => c.IsDefault)
                .ThenBy(c => c.Order)
                .ThenBy(c => c.Culture)
                .ToListAsync(ct))
            .Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic))
            .ToList();

    /// <summary>
    /// Applies a declaration's cultures. Empty means "not declared" (the existing cultures are left alone). The
    /// default culture's variant is <c>""</c> (no URL prefix); every other culture is a URL prefix. A declared
    /// culture's <c>public</c> flag is applied as declared (absent means public); the default culture is always
    /// public. Enabling a new culture whose tag is the first segment of an existing route is refused with a warning,
    /// so it can never shadow a live URL. A declared culture the database already has is kept even if it is not
    /// declared; a culture that is no longer declared keeps its public flag.
    /// </summary>
    private async Task SyncCulturesAsync(SiteDTO site, IReadOnlyList<SiteCultureDefinition> declared, CancellationToken ct)
    {
        if (declared.Count == 0)
            return;

        var normalized = new List<(string Culture, bool IsDefault, bool IsPublic)>();
        foreach (var entry in declared)
        {
            if (SiteCultures.Normalize(entry.Culture) is not { } culture)
            {
                _logger.Warning("Content seed declares an invalid culture '{Culture}' for site {SiteId}; it is ignored.", entry.Culture, site.Id);
                continue;
            }

            if (normalized.Exists(n => n.Culture == culture))
                continue;
            normalized.Add((culture, entry.IsDefault, entry.IsPublic));
        }

        if (normalized.Count == 0)
            return;

        var existing = await _context.Set<SiteCultureDTO>().Where(c => c.SiteId == site.Id).ToListAsync(ct);
        var existingByCulture = existing.ToDictionary(c => c.Culture, StringComparer.Ordinal);
        var firstSegments = await RouteFirstSegmentsAsync(site.Id, ct);

        var requestedDefault = normalized.FirstOrDefault(n => n.IsDefault).Culture ?? normalized[0].Culture;
        // The "" variant is the site's default culture, so changing which tag it maps to would leave existing default
        // content answering at bare URLs under the new tag and make existing rows of that tag unreachable. Keep the
        // existing default and warn instead.
        var existingDefault = existing.FirstOrDefault(c => c.IsDefault);
        if (existingDefault != null && !string.Equals(existingDefault.Culture, requestedDefault, StringComparison.Ordinal))
        {
            _logger.Warning(
                "The content seed tries to change site {SiteId}'s default culture from '{OldDefault}' to '{RequestedDefault}', but the default culture maps to the bare URL variant and cannot be changed; keeping '{OldDefault}'.",
                site.Id, existingDefault.Culture, requestedDefault, existingDefault.Culture);
            requestedDefault = existingDefault.Culture;
        }

        var enabled = new List<string>();
        foreach (var (culture, _, _) in normalized)
        {
            if (existingByCulture.ContainsKey(culture) || culture == requestedDefault)
            {
                enabled.Add(culture);
                continue;
            }

            if (firstSegments.Contains(culture))
            {
                _logger.Warning("Culture '{Culture}' declared for site {SiteId} is already the first segment of a route; it is not enabled.", culture, site.Id);
                continue;
            }

            enabled.Add(culture);
        }

        if (enabled.Count == 0)
            return;

        var defaultCulture = existingDefault?.Culture
                             ?? (enabled.Contains(requestedDefault) ? requestedDefault : enabled[0]);
        var changed = false;

        // The filtered unique index allows one default per site. EF may order the new default's update before the
        // old default's, which would collide on UX_SiteCultures_Default, so clear the old default in its own save
        // first (the same save-ordering fix as the other filtered unique indexes).
        var previousDefault = existing.FirstOrDefault(r => r.IsDefault && r.Culture != defaultCulture);
        if (previousDefault != null)
        {
            previousDefault.IsDefault = false;
            await _context.SaveChangesAsync(ct);
            changed = true;
        }

        for (var index = 0; index < enabled.Count; index++)
        {
            var culture = enabled[index];
            if (!existingByCulture.TryGetValue(culture, out var row))
            {
                row = new SiteCultureDTO { Id = Guid.NewGuid(), SiteId = site.Id, Culture = culture };
                _context.Set<SiteCultureDTO>().Add(row);
                existing.Add(row);
                changed = true;
            }

            var isDefault = culture == defaultCulture;
            // The default culture's URLs are bare, so it is public by definition.
            var isPublic = isDefault || normalized.First(n => n.Culture == culture).IsPublic;
            if (row.Order != index || row.IsDefault != isDefault || row.IsPublic != isPublic)
            {
                row.Order = index;
                row.IsDefault = isDefault;
                row.IsPublic = isPublic;
                changed = true;
            }
        }

        // A culture that is no longer declared keeps working, but it can no longer be the default when the seed
        // declares another one.
        foreach (var row in existing.Where(r => !enabled.Contains(r.Culture) && r.IsDefault && r.Culture != defaultCulture))
        {
            row.IsDefault = false;
            changed = true;
        }

        if (changed)
            await _context.SaveChangesAsync(ct);
    }

    /// <summary>The distinct first segments of the site's route patterns (lowercase), for the culture collision check.</summary>
    private async Task<HashSet<string>> RouteFirstSegmentsAsync(Guid siteId, CancellationToken ct)
    {
        // The site filter may not resolve yet (the registry is primed after this), so filter by id past it.
        var patterns = await _context.Set<CMSRouteDTO>()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .AsNoTracking()
            .Where(r => r.SiteId == siteId)
            .Select(r => r.Pattern)
            .ToListAsync(ct);

        return patterns
            .Select(p => p.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
            .Where(segment => !string.IsNullOrEmpty(segment))
            .Select(segment => segment!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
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
               site.DefaultPageLayoutNodeId,
               site.Cultures.OrderByDescending(c => c.IsDefault).ThenBy(c => c.Order).ThenBy(c => c.Culture, StringComparer.Ordinal)
                    .Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic))
                    .ToList());
}
