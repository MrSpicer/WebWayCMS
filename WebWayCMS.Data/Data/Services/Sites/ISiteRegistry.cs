namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Process-wide knowledge of the sites, their host names and their cultures (a singleton), read from the database on
/// first use and again after <see cref="Invalidate"/>. It knows every site but never which one is current: callers
/// name the site (<see cref="ISiteContext"/>).
/// </summary>
public interface ISiteRegistry
{
    /// <summary>The default site's id; null while there is none.</summary>
    Guid? DefaultSiteId { get; }

    /// <summary>Every site's id, the default site first.</summary>
    IReadOnlyList<Guid> SiteIds { get; }

    /// <summary>Whether any host name is set apart for the public site or the admin.</summary>
    bool UsesHostnameKinds { get; }

    /// <summary>The default tenant's id; null while there is none.</summary>
    Guid? DefaultTenantId { get; }

    /// <summary>Every active tenant's id.</summary>
    IReadOnlyList<Guid> TenantIds { get; }

    /// <summary>The tenant owning <paramref name="siteId"/>, or null.</summary>
    Guid? TenantOfSite(Guid? siteId);

    /// <summary>The sites of <paramref name="tenantId"/>, default first.</summary>
    IReadOnlyList<Guid> SiteIdsOfTenant(Guid tenantId);

    /// <summary>
    /// The enabled cultures of <paramref name="siteId"/>, ordered (the default first); empty for a site with none, an
    /// unknown site and null.
    /// </summary>
    IReadOnlyList<SiteCultureInfo> CulturesOf(Guid? siteId);

    /// <summary>The site of a normalized host name (<see cref="SiteHostnames.Normalize"/>), or null.</summary>
    SiteHostnameInfo? FindHostname(string hostname);

    /// <summary>The site's primary host name (the primary one, else the first), or null for a site with none.</summary>
    string? PrimaryHostname(Guid? siteId);

    /// <summary>The host name for the site's page links: the primary one, or the first that is not set apart for the admin; null for none.</summary>
    string? PublicHostname(Guid? siteId);

    /// <summary>
    /// The host name for the site's admin and account links when some of its names are set apart: an admin one, else one that
    /// serves both. Null when none are set apart (any name will do) or only public ones are left.
    /// </summary>
    string? AdminHostname(Guid? siteId);

    /// <summary>The site's public and admin theme names, or null for an unknown site; both null when none are set.</summary>
    SiteThemes? ThemesOf(Guid? siteId);

    /// <summary>Makes the next read load the sites again; called after every change of a site.</summary>
    void Invalidate();
}
