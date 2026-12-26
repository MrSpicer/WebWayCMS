using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Themes;

namespace WebWayCMS.Data.Services.Sites;

/// <inheritdoc cref="ISiteService"/>
public sealed class SiteService : ISiteService
{
    internal const string GeneratedSiteName = "Default site";
    internal const string UnnamedSiteName = "Site";
    internal const string NoContentDatabaseMessage = "No content database is available to check the site.";
    internal const string DeleteContentFailedMessage = "The site's content could not be deleted.";
    internal const string HasContentMessage = "The site still has content; delete or move its items first.";
    internal const string UnreachableContentMessage = "The database of the site's tenant can't be read, so the site can't be checked for content.";

    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<SiteService>();
    private readonly DbContext _context;
    private readonly CmsDbContext? _routes;
    private readonly ISiteRegistry _registry;
    private readonly ISiteSettings? _siteSettings;
    private readonly Tenancy.ITenantMirror? _mirror;
    private readonly IServiceScopeFactory? _scopes;
    private readonly ISitePreparer? _preparer;
    private readonly IThemeCatalog? _themes;

    public SiteService(DbContext context, ISiteRegistry registry, CmsDbContext? routes = null, ISiteSettings? siteSettings = null,
        Tenancy.ITenantMirror? mirror = null, IServiceScopeFactory? scopes = null, ISitePreparer? preparer = null,
        IThemeCatalog? themes = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _routes = routes ?? context as CmsDbContext;
        _siteSettings = siteSettings;
        _mirror = mirror;
        _scopes = scopes;
        _preparer = preparer;
        _themes = themes;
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
        var layouts = await DefaultPageLayoutsAsync(sites, ct);
        return sites.Select(s => ToInfo(s, layouts.GetValueOrDefault(s.Id))).ToList();
    }

    public async Task<SiteInfo?> GetAsync(Guid siteId, CancellationToken ct = default)
    {
        var site = await _context.Set<SiteDTO>()
            .AsNoTracking()
            .Include(s => s.Hostnames)
            .Include(s => s.Cultures)
            .FirstOrDefaultAsync(s => s.Id == siteId, ct);
        return site == null ? null : ToInfo(site, (await DefaultPageLayoutsAsync([site], ct)).GetValueOrDefault(siteId));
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
            // The sites' own tenants: a declaration that changes a site names no tenant.
            var ids = sites.Select(s => s.Id).ToList();
            var tenants = await _context.Set<SiteDTO>().AsNoTracking()
                .Where(s => ids.Contains(s.Id)).Select(s => s.TenantId).Distinct().ToListAsync(ct);
            foreach (var tenant in tenants)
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
        // Only a language that is not enabled yet can collide with a route.
        var firstSegments = normalized.TrueForAll(n => existingByCulture.ContainsKey(n.Culture)) ? [] : await RouteFirstSegmentsAsync(site, ct);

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

            if (firstSegments == null)
            {
                _logger.Warning("Culture '{Culture}' declared for site {SiteId} is not enabled: the site's routes can't be read, so it could hide a page.", culture, site.Id);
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

    /// <summary>
    /// The distinct first segments of the site's route patterns (lowercase), for the culture collision check; null when
    /// the database of the site's tenant can't be read.
    /// </summary>
    private async Task<HashSet<string>?> RouteFirstSegmentsAsync(SiteDTO site, CancellationToken ct)
    {
        if (await HasNoDatabaseAsync(site.TenantId, ct))
            return [];

        try
        {
            return await InTenantAsync(site.TenantId, ReadAsync, _routes
                ?? throw new InvalidOperationException("Reading route patterns needs a content context."));
        }
        catch (Exception ex) when (HasOwnDatabase(site.TenantId) && !ct.IsCancellationRequested)
        {
            _logger.Error(ex, "The routes of site {SiteId} could not be read from the database of tenant {TenantId}.", site.Id, site.TenantId);
            return null;
        }

        async Task<HashSet<string>?> ReadAsync(DbContext content)
        {
            // This runs outside any site's scope, so filter by id past the site filter.
            var patterns = await content.Set<CMSRouteDTO>()
                .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
                .AsNoTracking()
                .Where(r => r.SiteId == site.Id)
                .Select(r => r.Pattern)
                .ToListAsync(ct);

            return patterns
                .Select(p => p.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
                .Where(segment => !string.IsNullOrEmpty(segment))
                .Select(segment => segment!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static bool HasOwnDatabase(Guid tenantId)
        => tenantId != Guid.Empty && tenantId != Tenancy.TenantDefaults.DefaultTenantId;

    /// <summary>Whether the site's tenant never had a database, and so has no content.</summary>
    private async Task<bool> HasNoDatabaseAsync(Guid tenantId, CancellationToken ct)
        => _context is CatalogDbContext catalog
           && await catalog.Tenants.AnyAsync(t => t.Id == tenantId && !t.IsDefault && t.ConnectionString == null, ct);

    /// <summary>
    /// Runs <paramref name="run"/> on the content database of <paramref name="tenantId"/>; on <paramref name="without"/>
    /// when no scope can be opened for it.
    /// </summary>
    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<DbContext, Task<T>> run, DbContext without)
    {
        if (_scopes == null)
            return await run(without);
        using var tenant = Tenancy.TenantOverrideScope.Use(HasOwnDatabase(tenantId) ? tenantId : Tenancy.TenantDefaults.DefaultTenantId);
        using var scope = _scopes.CreateScope();
        return await run(scope.ServiceProvider.GetRequiredService<CmsDbContext>());
    }

    /// <summary>
    /// Runs <paramref name="run"/> where the site row holding the default page layout is: the layout is a node of the
    /// tenant's own database, so its reference is kept in the site row there, never in the catalog's.
    /// </summary>
    private Task<T> InSiteRowsAsync<T>(Guid tenantId, Func<DbContext, Task<T>> run)
        => HasOwnDatabase(tenantId) ? InTenantAsync(tenantId, run, _context) : run(_context);

    /// <summary>The default page layout of each site that has one. A tenant whose database can't be read is left out.</summary>
    private async Task<Dictionary<Guid, Guid?>> DefaultPageLayoutsAsync(IReadOnlyCollection<SiteDTO> sites, CancellationToken ct)
    {
        var layouts = sites.Where(s => !HasOwnDatabase(s.TenantId)).ToDictionary(s => s.Id, s => s.DefaultPageLayoutNodeId);
        foreach (var tenant in sites.Where(s => HasOwnDatabase(s.TenantId)).GroupBy(s => s.TenantId, s => s.Id))
        {
            var ids = tenant.ToList();
            try
            {
                foreach (var row in await InSiteRowsAsync(tenant.Key, c => c.Set<SiteDTO>().AsNoTracking()
                             .Where(s => ids.Contains(s.Id)).Select(s => new { s.Id, s.DefaultPageLayoutNodeId }).ToListAsync(ct)))
                    layouts[row.Id] = row.DefaultPageLayoutNodeId;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warning(ex, "The default page layouts of tenant {TenantId}'s sites could not be read from its database.", tenant.Key);
            }
        }
        return layouts;
    }

    public async Task<bool> SetDefaultPageLayoutAsync(Guid siteId, Guid? pageLayoutNodeId, CancellationToken ct = default)
    {
        var tenantId = await _context.Set<SiteDTO>().AsNoTracking()
            .Where(s => s.Id == siteId).Select(s => (Guid?)s.TenantId).FirstOrDefaultAsync(ct);
        return tenantId is { } tenant && await InSiteRowsAsync(tenant, SetAsync);

        async Task<bool> SetAsync(DbContext sites)
        {
            var site = await sites.Set<SiteDTO>().FirstOrDefaultAsync(s => s.Id == siteId, ct);
            if (site == null)
                return false;

            if (site.DefaultPageLayoutNodeId != pageLayoutNodeId)
            {
                site.DefaultPageLayoutNodeId = pageLayoutNodeId;
                await sites.SaveChangesAsync(ct);
                _logger.Information("Site {SiteId}'s default page layout is now {PageLayoutNodeId}.", siteId, pageLayoutNodeId);
            }

            return true;
        }
    }

    public async Task<(bool Success, string? ErrorMessage)> SetThemesAsync(
        Guid siteId, string? publicTheme, string? adminTheme, CancellationToken ct = default)
    {
        var site = await TrackedSiteAsync(s => s.Id == siteId, ct);
        // A side that keeps its theme is not checked: one uninstalled since must not block a change of the other side.
        var publicChoice = ChooseTheme(publicTheme, site?.PublicTheme, admin: false);
        if (publicChoice.Error != null)
            return (false, publicChoice.Error);
        var adminChoice = ChooseTheme(adminTheme, site?.AdminTheme, admin: true);
        if (adminChoice.Error != null)
            return (false, adminChoice.Error);
        if (site == null)
            return (false, "Site not found.");

        if (site.PublicTheme != publicChoice.Name || site.AdminTheme != adminChoice.Name)
        {
            site.PublicTheme = publicChoice.Name;
            site.AdminTheme = adminChoice.Name;
            await _context.SaveChangesAsync(ct);
            _logger.Information("Site {SiteId}'s themes are now public: {PublicTheme}, admin: {AdminTheme}.",
                siteId, publicChoice.Name, adminChoice.Name);
            _registry.Invalidate();
            await MirrorAsync(site.TenantId, ct);
        }
        return (true, null);
    }

    private (string? Name, string? Error) ChooseTheme(string? name, string? stored, bool admin)
        => stored != null && string.Equals(name?.Trim(), stored, StringComparison.OrdinalIgnoreCase)
            ? (stored, null)
            : ResolveTheme(name, admin);

    public async Task<IReadOnlyList<Guid>> GetSitesUsingDefaultPageLayoutAsync(Guid pageLayoutNodeId, CancellationToken ct = default)
    {
        // A layout is a node of one tenant's database, the one this request reads content from, and so are the site rows
        // that can name it.
        return await (_routes ?? _context).Set<SiteDTO>()
            .AsNoTracking()
            .Where(s => s.DefaultPageLayoutNodeId == pageLayoutNodeId)
            .Select(s => s.Id)
            .ToListAsync(ct);
    }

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

        if (ApplyDeclaredThemes(site, declaration))
            changed = true;

        if (changed)
            await _context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Fills a theme setting the seed names while the site has none; an installed value is never replaced.
    /// </summary>
    private bool ApplyDeclaredThemes(SiteDTO site, SiteDefinition declaration)
    {
        var changed = false;
        if (site.PublicTheme == null && !string.IsNullOrWhiteSpace(declaration.PublicTheme))
        {
            var choice = ResolveTheme(declaration.PublicTheme, admin: false);
            if (choice.Error == null)
            {
                site.PublicTheme = choice.Name;
                changed = true;
            }
            else
                _logger.Warning("Content seed '{Source}' declares public theme '{Theme}' for site {SiteId}; it is ignored: {Error}",
                    declaration.Source, declaration.PublicTheme, site.Id, choice.Error);
        }
        if (site.AdminTheme == null && !string.IsNullOrWhiteSpace(declaration.AdminTheme))
        {
            var choice = ResolveTheme(declaration.AdminTheme, admin: true);
            if (choice.Error == null)
            {
                site.AdminTheme = choice.Name;
                changed = true;
            }
            else
                _logger.Warning("Content seed '{Source}' declares admin theme '{Theme}' for site {SiteId}; it is ignored: {Error}",
                    declaration.Source, declaration.AdminTheme, site.Id, choice.Error);
        }
        return changed;
    }

    private (string? Name, string? Error) ResolveTheme(string? name, bool admin)
    {
        if (string.IsNullOrWhiteSpace(name))
            return (null, null);
        var installed = _themes?.Find(name.Trim());
        if (installed == null)
            return (null, $"Theme '{name.Trim()}' is not installed.");
        if (admin && !installed.SupportsAdmin)
            return (null, $"Theme '{installed.Name}' does not support the admin theme.");
        if (!admin && !installed.SupportsPublic)
            return (null, $"Theme '{installed.Name}' does not support the public theme.");
        return (installed.Name, null);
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
        if (currentDefault != null && currentDefault.TenantId != target.TenantId)
            await MirrorAsync(currentDefault.TenantId, ct);
        await MirrorAsync(target.TenantId, ct);
        return true;
    }

    public Task<(bool Success, string? ErrorMessage)> DeleteAsync(Guid siteId, CancellationToken ct = default)
        => DeleteAsync(siteId, deleteContent: false, ct);

    public async Task<(bool Success, string? ErrorMessage)> DeleteAsync(Guid siteId, bool deleteContent, CancellationToken ct = default)
    {
        var site = await _context.Set<SiteDTO>().Include(s => s.Hostnames).Include(s => s.Cultures)
            .FirstOrDefaultAsync(s => s.Id == siteId, ct);
        if (site == null)
            return (false, "Site not found.");
        if (site.IsDefault)
            return (false, "The default site cannot be deleted; make another site the default first.");
        if (await RemoveContentAsync(site, deleteContent, ct) is { } refusal)
            return (false, refusal);
        if (_context is CatalogDbContext)
            _context.Set<SiteSettingDTO>().RemoveRange(await _context.Set<SiteSettingDTO>()
                .Where(s => s.Scope == SiteSettingScope.Site && s.ScopeId == siteId).ToListAsync(ct));
        _context.Set<SiteHostnameDTO>().RemoveRange(site.Hostnames);
        _context.Set<SiteCultureDTO>().RemoveRange(site.Cultures);
        _context.Set<SiteDTO>().Remove(site);
        await _context.SaveChangesAsync(ct);
        _registry.Invalidate();
        await MirrorAsync(site.TenantId, ct);
        return (true, null);
    }

    /// <summary>
    /// Removes what the database of the site's own tenant still holds of the site, or says why the site can't be deleted:
    /// content that is not deleted refuses it unless <paramref name="deleteContent"/>.
    /// </summary>
    private async Task<string?> RemoveContentAsync(SiteDTO site, bool deleteContent, CancellationToken ct)
    {
        if (_scopes == null)
            return _routes == null ? NoContentDatabaseMessage : await RemoveAsync(_routes, null);
        if (await HasNoDatabaseAsync(site.TenantId, ct))
            return null;

        try
        {
            using var tenant = Tenancy.TenantOverrideScope.Use(HasOwnDatabase(site.TenantId) ? site.TenantId : Tenancy.TenantDefaults.DefaultTenantId);
            using var scope = _scopes.CreateScope();
            return await RemoveAsync(scope.ServiceProvider.GetRequiredService<CmsDbContext>(), scope.ServiceProvider.GetService<ContentStoreHooks>());
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Error(ex, "The content of site {SiteId} could not be read from or removed from the database of tenant {TenantId}.", site.Id, site.TenantId);
            return deleteContent ? DeleteContentFailedMessage : UnreachableContentMessage;
        }

        async Task<string?> RemoveAsync(CmsDbContext content, ContentStoreHooks? hooks)
        {
            var nodes = await content.Set<ContentNode>().IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
                .Where(n => n.SiteId == site.Id).ToListAsync(ct);
            if (!deleteContent && nodes.Exists(n => !n.IsDeleted))
                return HasContentMessage;
            await RemoveSiteContentAsync(content, hooks, site.Id, nodes, ct);
            return null;
        }
    }

    /// <summary>
    /// Removes a site's nodes for good (the database removes their versions with them), its routes, its seed ledger and its recycle bin
    /// entries in one transaction. A node that was only marked deleted, and a route, still refer to the site.
    /// </summary>
    private static async Task RemoveSiteContentAsync(
        CmsDbContext content, ContentStoreHooks? hooks, Guid siteId, List<ContentNode> nodes, CancellationToken ct)
    {
        await using var transaction = content.Database.IsRelational() && content.Database.CurrentTransaction == null
            ? await content.Database.BeginTransactionAsync(ct)
            : null;

        // The site row names its default page layout, which is one of the nodes.
        var row = await content.Set<SiteDTO>().FirstOrDefaultAsync(s => s.Id == siteId, ct);
        if (row is { DefaultPageLayoutNodeId: not null })
        {
            row.DefaultPageLayoutNodeId = null;
            await content.SaveChangesAsync(ct);
        }

        // What other tables keep of these versions goes with them (e.g. the page history entries that captured them).
        if (hooks != null)
            await hooks.VersionsDeletingAsync(await content.Set<ContentVersion>().IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
                .Where(v => v.Node.SiteId == siteId).Select(v => v.Id).ToListAsync(ct), ct);

        content.Set<CMSRouteDTO>().RemoveRange(await content.Set<CMSRouteDTO>().IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(r => r.SiteId == siteId).ToListAsync(ct));
        content.Set<ContentSeedRecordDTO>().RemoveRange(await content.Set<ContentSeedRecordDTO>()
            .Where(r => r.SiteId == siteId).ToListAsync(ct));
        content.Set<RecycleBinEntryDTO>().RemoveRange(await content.Set<RecycleBinEntryDTO>().IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(e => e.SiteId == siteId).ToListAsync(ct));
        content.Set<ContentNode>().RemoveRange(nodes);
        await content.SaveChangesAsync(ct);
        if (transaction != null)
            await transaction.CommitAsync(ct);
    }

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
        if (_preparer != null)
            await _preparer.PrepareAsync([site.Id], failsTenant: false, ct);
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

    private static SiteInfo ToInfo(SiteDTO site, Guid? defaultPageLayoutNodeId)
        => new(site.Id, site.Name, site.IsDefault,
               site.Hostnames.OrderByDescending(h => h.IsPrimary).ThenBy(h => h.Hostname, StringComparer.Ordinal).Select(h => h.Hostname).ToList(),
               defaultPageLayoutNodeId,
               site.Cultures.OrderByDescending(c => c.IsDefault).ThenBy(c => c.Order).ThenBy(c => c.Culture, StringComparer.Ordinal)
                    .Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic))
                    .ToList(),
               site.TenantId)
        {
            HostnameKinds = site.Hostnames.ToDictionary(h => h.Hostname, h => h.Kind, StringComparer.Ordinal),
            PublicTheme = site.PublicTheme,
            AdminTheme = site.AdminTheme
        };
}
