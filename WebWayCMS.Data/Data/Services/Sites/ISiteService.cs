namespace WebWayCMS.Data.Services.Sites;

/// <summary>Reads the sites and ensures the default one exists.</summary>
public interface ISiteService
{
    /// <summary>Every site, the default first, then by name.</summary>
    Task<IReadOnlyList<SiteInfo>> ListAsync(CancellationToken ct = default);

    /// <summary>The site <paramref name="siteId"/>, or null.</summary>
    Task<SiteInfo?> GetAsync(Guid siteId, CancellationToken ct = default);

    /// <summary>
    /// Makes sure a default site exists and returns its id. With none, the first of <paramref name="declared"/>
    /// becomes it (a warning names any other declared id), else one is generated ("Default site"). An existing
    /// default site that a declaration names gets the declaration's name and host names; one with a different id is
    /// kept, with a warning (a site's id never changes). Two hosts booting one database at once race on the
    /// default-site index; the loser reads the winner's site.
    /// </summary>
    Task<Guid> EnsureDefaultSiteAsync(IReadOnlyList<SiteDefinition> declared, CancellationToken ct = default);

    /// <summary>
    /// Sets (or, with null, clears) site <paramref name="siteId"/>'s default page layout. Returns false when the site does
    /// not exist; an unchanged value writes nothing. The caller checks that the node is a page layout.
    /// </summary>
    Task<bool> SetDefaultPageLayoutAsync(Guid siteId, Guid? pageLayoutNodeId, CancellationToken ct = default);

    /// <summary>The ids of the sites whose default page layout is <paramref name="pageLayoutNodeId"/>.</summary>
    Task<IReadOnlyList<Guid>> GetSitesUsingDefaultPageLayoutAsync(Guid pageLayoutNodeId, CancellationToken ct = default);
}
