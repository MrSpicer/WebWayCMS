using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Data.Services.Sites;

/// <inheritdoc cref="ISiteService"/>
public sealed class SiteService : ISiteService
{
    internal const string GeneratedSiteName = "Default site";
    internal const string UnnamedSiteName = "Site";
    internal const string NoContentDatabaseMessage = "No content database is available to check the site.";
    internal const string HasContentMessage = "The site still has content; delete or move its items first.";
    internal const string UnreachableContentMessage = "The database of the site's tenant can't be read, so the site can't be checked for content.";

    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<SiteService>();
    private readonly DbContext _context;
    private readonly CmsDbContext? _routes;
    private readonly ISiteRegistry _registry;
    private readonly ISiteSettings? _siteSettings;
    private readonly Tenancy.ITenantMirror? _mirror;
    private readonly IServiceScopeFactory? _scopes;

    public SiteService(DbContext context, ISiteRegistry registry, CmsDbContext? routes = null, ISiteSettings? siteSettings = null,
        Tenancy.ITenantMirror? mirror = null, IServiceScopeFactory? scopes = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _routes = routes ?? context as CmsDbContext;
        _siteSettings = siteSettings;
        _mirror = mirror;
        _scopes = scopes;
    }

    private async Task ApplySettingsAsync(Guid siteId, IReadOnlyDictionary<string, string> settings, string source, CancellationToken ct)
    {
        if (_siteSettings == null || settings.Count == 0)
            return;
        foreach (var (key, value) in settings)
        {
            if (!SiteSettingKeys.IsAllowed(key) || SiteSettingKeys.IsSecretKey(key))
            {
                _logger.Warning("Content seed '{Source}' declares setting '{Key}' for site {SiteId}, which is refused (unknown or secret); it is skipped.", source, key, siteId);
                continue;
            }
            var (success, error) = await _siteSettings.SetAsync(SiteSettingScope.Site, siteId, key, value ?? string.Empty, isSecret: false, ct);
            if (!success)
                _logger.Warning("Content seed '{Source}' setting '{Key}' for site {SiteId} was not saved: {Error}", source, key, siteId, error);
        }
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

    public async Task<Guid> EnsureSitesAsync(IReadOnlyList<SiteDefinition> declared, CancellationToken ct = default)
    {
        var sites = SiteDeclarations.Merge(declared);
        var declaredDefault = sites.FirstOrDefault(s => s.IsDefault);

        var defaultSite = await TrackedSiteAsync(s => s.IsDefault, ct)
                          ?? await CreateDefaultSiteAsync(declaredDefault, ct);

        // The default site first: its default language is the one every other site must share.
        if (sites.FirstOrDefault(s => s.Id == defaultSite.Id) is { } declaration)
        {
            await SyncAsync(defaultSite, declaration, ct);
            await SyncCulturesAsync(defaultSite, declaration.Cultures, ct);
            await ApplySettingsAsync(defaultSite.Id, declaration.Settings, declaration.Source, ct);
            if (!declaration.IsDefault)
                _logger.Warning("Content seed '{Source}' declares site {DeclaredSiteId} as the default, but the database's default site is {SiteId}, which is kept.",
                    declaredDefault!.Source, declaredDefault.Id, defaultSite.Id);
        }

        foreach (var site in sites.Where(s => s.Id != defaultSite.Id))
        {
            if (site.IsDefault && sites.All(s => s.Id != defaultSite.Id) && await TrackedSiteAsync(s => s.Id == site.Id, ct) == null)
            {
                // The installation's one site, under an id the database does not use: its content stays in the existing one.
                _logger.Warning("Content seed '{Source}' declares site {DeclaredSiteId}, but the database's default site is {SiteId}; a site's id never changes, so the declaration is ignored.",
                    site.Source, site.Id, defaultSite.Id);
                continue;
            }

            await EnsureSiteAsync(site, defaultSite.Id, ct);
        }

        _registry.Invalidate();
        if (_mirror != null)
        {
            var tenants = sites.Select(s => s.TenantId ?? Tenancy.TenantDefaults.DefaultTenantId).ToList();
            var defaultTenant = sites.FirstOrDefault(s => s.Id == defaultSite.Id)?.TenantId;
            if (defaultTenant is { } dt && dt != Guid.Empty) tenants.Add(dt);
            foreach (var tenant in tenants.Distinct())
                await _mirror.TryMirrorAsync(tenant, ct);
        }
        return defaultSite.Id;
    }

    /// <summary>Creates or syncs a declared site that is not the default one, unless its default language differs.</summary>
    private async Task EnsureSiteAsync(SiteDefinition declaration, Guid defaultSiteId, CancellationToken ct)
    {
        var shared = await DefaultCultureAsync(defaultSiteId, ct);
        if (DeclaredDefaultCulture(declaration) is { } culture && shared != null && culture != shared)
        {
            _logger.Warning("Content seed '{Source}' declares site {SiteId} with the default language '{Culture}', but the sites share the default language '{DefaultCulture}'; the site block and its content are skipped.",
                declaration.Source, declaration.Id, culture, shared);
            return;
        }

        var site = await TrackedSiteAsync(s => s.Id == declaration.Id, ct) ?? await CreateSiteAsync(declaration, ct);
        if (declaration.TenantId is { } tenantId && tenantId != Guid.Empty && site.TenantId != tenantId)
            site.TenantId = tenantId;
        await SyncAsync(site, declaration, ct);
        await SyncCulturesAsync(site, declaration.Cultures, ct);
        await ApplySettingsAsync(site.Id, declaration.Settings, declaration.Source, ct);
    }

    private async Task<SiteDTO> CreateSiteAsync(SiteDefinition declaration, CancellationToken ct)
    {
        var site = new SiteDTO { Id = declaration.Id, TenantId = declaration.TenantId ?? Tenancy.TenantDefaults.DefaultTenantId, Name = NameOf(declaration) ?? UnnamedSiteName, CreatedUtc = DateTime.UtcNow };
        _context.Set<SiteDTO>().Add(site);
        var saved = await SaveOrReadWinnerAsync(site, s => s.Id == declaration.Id, ct);
        if (ReferenceEquals(saved, site))
            _logger.Information("Created site {SiteId} ({SiteName}) declared by the content seed.", site.Id, site.Name);
        return saved;
    }

    private async Task<string?> DefaultCultureAsync(Guid siteId, CancellationToken ct)
        => await _context.Set<SiteCultureDTO>().AsNoTracking()
            .Where(c => c.SiteId == siteId && c.IsDefault)
            .Select(c => c.Culture)
            .FirstOrDefaultAsync(ct);

    /// <summary>The default language a declaration asks for (the marked one, else the first valid one), or null when it names none.</summary>
    private static string? DeclaredDefaultCulture(SiteDefinition declaration)
        => declaration.Cultures
            .Select(c => (Culture: SiteCultures.Normalize(c.Culture), c.IsDefault))
            .Where(c => c.Culture != null)
            .OrderByDescending(c => c.IsDefault)
            .Select(c => c.Culture)
            .FirstOrDefault();

    private static string? NameOf(SiteDefinition? declaration)
        => string.IsNullOrWhiteSpace(declaration?.Name) ? null : declaration.Name.Trim();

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
        // This runs outside any site's scope, so filter by id past the site filter.
        var patterns = await (_routes ?? throw new InvalidOperationException("Reading route patterns needs a content context.")).Set<CMSRouteDTO>()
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
            if (declaredSite.TenantId == Guid.Empty)
                declaredSite.TenantId = Tenancy.TenantDefaults.DefaultTenantId;
            return await SaveOrReadWinnerAsync(declaredSite, s => s.IsDefault, ct);
        }

        var site = new SiteDTO
        {
            Id = declaration?.Id ?? Guid.NewGuid(),
            TenantId = declaration?.TenantId ?? Tenancy.TenantDefaults.DefaultTenantId,
            Name = NameOf(declaration) ?? GeneratedSiteName,
            IsDefault = true,
            CreatedUtc = DateTime.UtcNow
        };
        _context.Set<SiteDTO>().Add(site);
        var saved = await SaveOrReadWinnerAsync(site, s => s.IsDefault, ct);
        if (ReferenceEquals(saved, site))
            _logger.Information(declaration == null
                ? "Created the default site {SiteId} ({SiteName})."
                : "Created the default site {SiteId} ({SiteName}) declared by the content seed.", site.Id, site.Name);
        return saved;
    }

    /// <summary>
    /// Saves <paramref name="site"/>. When another host saved it first (the default-site index or the key refuses this
    /// one: <see cref="DbUpdateException"/> on the database, an exception from the
    /// InMemory store or change tracker), the change is abandoned and the winner is returned: what
    /// <paramref name="winner"/> finds.
    /// </summary>
    private async Task<SiteDTO> SaveOrReadWinnerAsync(
        SiteDTO site, System.Linq.Expressions.Expression<Func<SiteDTO, bool>> winner, CancellationToken ct)
    {
        try
        {
            await _context.SaveChangesAsync(ct);
            return site;
        }
        catch (Exception ex) when (ex is DbUpdateException or ArgumentException or InvalidOperationException)
        {
            _context.ChangeTracker.Clear();
            return await TrackedSiteAsync(winner, ct)
                   ?? throw new InvalidOperationException($"Site {site.Id} could not be created.", ex);
        }
    }

    /// <summary>Gives a site the declaration's name and host names, when they differ.</summary>
    private async Task SyncAsync(SiteDTO site, SiteDefinition declaration, CancellationToken ct)
    {
        var changed = false;
        if (NameOf(declaration) is { } name && site.Name != name)
        {
            site.Name = name;
            changed = true;
        }

        var hostnames = await AvailableHostnamesAsync(site.Id, declaration, ct);
        var current = site.Hostnames.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname, StringComparer.Ordinal).Select(h => (h.Hostname, h.Kind));
        if (!current.SequenceEqual(hostnames))
        {
            // Added explicitly: a row with its key already set, reached only through the navigation, would be taken
            // for an existing one.
            _context.Set<SiteHostnameDTO>().RemoveRange(site.Hostnames);
            _context.Set<SiteHostnameDTO>().AddRange(hostnames
                .Select((h, i) => new SiteHostnameDTO { Id = Guid.NewGuid(), SiteId = site.Id, Hostname = h.Hostname, Kind = h.Kind, IsPrimary = i == 0 }));
            changed = true;
        }

        if (changed)
            await _context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// The declaration's host names, normalized (trimmed, lowercase, distinct), primary first then by name, without
    /// invalid ones and ones another site holds (each logged).
    /// </summary>
    private async Task<List<(string Hostname, SiteHostnameKind Kind)>> AvailableHostnamesAsync(Guid siteId, SiteDefinition declaration, CancellationToken ct)
    {
        var normalized = new List<string>();
        var kinds = new Dictionary<string, SiteHostnameKind>(StringComparer.Ordinal);
        foreach (var raw in declaration.Hostnames)
        {
            if (SiteHostnames.Normalize(raw) is { } hostname)
            {
                if (kinds.TryAdd(hostname, declaration.HostnameKinds.GetValueOrDefault(raw)))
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
        return available.Take(1).Concat(available.Skip(1).Order(StringComparer.Ordinal)).Select(h => (h, kinds[h])).ToList();
    }

    private Task<SiteDTO?> TrackedSiteAsync(System.Linq.Expressions.Expression<Func<SiteDTO, bool>> predicate, CancellationToken ct)
        => _context.Set<SiteDTO>().Include(s => s.Hostnames).FirstOrDefaultAsync(predicate, ct);


    public async Task<bool> SetDefaultAsync(Guid siteId, CancellationToken ct = default)
    {
        var target = await TrackedSiteAsync(s => s.Id == siteId, ct);
        if (target == null)
            return false;
        if (target.IsDefault)
            return true;
        var currentDefault = await TrackedSiteAsync(s => s.IsDefault, ct);
        if (currentDefault != null)
        {
            currentDefault.IsDefault = false;
            await _context.SaveChangesAsync(ct);
        }
        target.IsDefault = true;
        await _context.SaveChangesAsync(ct);
        _registry.Invalidate();
        if (currentDefault != null)
            await MirrorAsync(currentDefault.TenantId, ct);
        return true;
    }

    public async Task<(bool Success, string? ErrorMessage)> DeleteAsync(Guid siteId, CancellationToken ct = default)
    {
        var site = await _context.Set<SiteDTO>().Include(s => s.Hostnames).Include(s => s.Cultures)
            .FirstOrDefaultAsync(s => s.Id == siteId, ct);
        if (site == null)
            return (false, "Site not found.");
        if (site.IsDefault)
            return (false, "The default site cannot be deleted; make another site the default first.");
        if (await ContentRefusalAsync(site, ct) is { } refusal)
            return (false, refusal);
        _context.Set<SiteHostnameDTO>().RemoveRange(site.Hostnames);
        _context.Set<SiteCultureDTO>().RemoveRange(site.Cultures);
        _context.Set<SiteDTO>().Remove(site);
        await _context.SaveChangesAsync(ct);
        _registry.Invalidate();
        await MirrorAsync(site.TenantId, ct);
        return (true, null);
    }

    /// <summary>Why the site's content forbids deleting it, or null. Reads the database of the site's own tenant.</summary>
    private async Task<string?> ContentRefusalAsync(SiteDTO site, CancellationToken ct)
    {
        if (_scopes == null)
            return _routes == null ? NoContentDatabaseMessage : await HasContentAsync(_routes, site.Id, ct) ? HasContentMessage : null;

        var tenantId = site.TenantId == Guid.Empty ? Tenancy.TenantDefaults.DefaultTenantId : site.TenantId;
        // A tenant that never had a database has no content.
        if (_context is CatalogDbContext catalog
            && await catalog.Tenants.AnyAsync(t => t.Id == tenantId && !t.IsDefault && t.ConnectionString == null, ct))
            return null;

        try
        {
            using var tenant = Tenancy.TenantOverrideScope.Use(tenantId);
            using var scope = _scopes.CreateScope();
            return await HasContentAsync(scope.ServiceProvider.GetRequiredService<CmsDbContext>(), site.Id, ct) ? HasContentMessage : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Error(ex, "The content of site {SiteId} could not be read from the database of tenant {TenantId}.", site.Id, tenantId);
            return UnreachableContentMessage;
        }
    }

    private static Task<bool> HasContentAsync(CmsDbContext content, Guid siteId, CancellationToken ct)
        => content.Set<ContentNode>().IgnoreQueryFilters([CmsQueryFilters.Site])
            .AnyAsync(n => n.SiteId == siteId && !n.IsDeleted, ct);

    private Task MirrorAsync(Guid tenantId, CancellationToken ct)
        => _mirror?.TryMirrorAsync(tenantId, ct) ?? Task.CompletedTask;

    public async Task<SiteInfo?> CreateAsync(SiteDefinition declaration, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        if (declaration.Id == Guid.Empty)
            return null;
        if (await TrackedSiteAsync(s => s.Id == declaration.Id, ct) != null)
            return null;
        var site = new SiteDTO
        {
            Id = declaration.Id,
            TenantId = declaration.TenantId ?? Tenancy.TenantDefaults.DefaultTenantId,
            Name = NameOf(declaration) ?? UnnamedSiteName,
            CreatedUtc = DateTime.UtcNow
        };
        _context.Set<SiteDTO>().Add(site);
        await _context.SaveChangesAsync(ct);
        await SyncAsync(site, declaration, ct);
        await SyncCulturesAsync(site, declaration.Cultures, ct);
        await ApplySettingsAsync(site.Id, declaration.Settings, declaration.Source, ct);
        _registry.Invalidate();
        await MirrorAsync(site.TenantId, ct);
        return await GetAsync(site.Id, ct);
    }

    public async Task<bool> RenameAsync(Guid siteId, string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        var site = await TrackedSiteAsync(s => s.Id == siteId, ct);
        if (site == null)
            return false;
        site.Name = name.Trim();
        await _context.SaveChangesAsync(ct);
        _registry.Invalidate();
        await MirrorAsync(site.TenantId, ct);
        return true;
    }

    private static SiteInfo ToInfo(SiteDTO site)
        => new(site.Id, site.Name, site.IsDefault,
               site.Hostnames.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname, StringComparer.Ordinal).Select(h => h.Hostname).ToList(),
               site.DefaultPageLayoutNodeId,
               site.Cultures.OrderByDescending(c => c.IsDefault).ThenBy(c => c.Order).ThenBy(c => c.Culture, StringComparer.Ordinal)
                    .Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic))
                    .ToList(),
               site.TenantId)
        {
            HostnameKinds = site.Hostnames.ToDictionary(h => h.Hostname, h => h.Kind, StringComparer.Ordinal)
        };
}
