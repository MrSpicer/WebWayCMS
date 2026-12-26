namespace WebWayCMS.Data.Services.Sites;

/// <summary>Reads the sites and creates or syncs the declared ones.</summary>
public interface ISiteService
{
    /// <summary>Every site, the default first, then by name.</summary>
    Task<IReadOnlyList<SiteInfo>> ListAsync(CancellationToken ct = default);

    /// <summary>The site <paramref name="siteId"/>, or null.</summary>
    Task<SiteInfo?> GetAsync(Guid siteId, CancellationToken ct = default);

    /// <summary>
    /// Makes sure a default site and every site of <paramref name="declared"/> exist, and returns the default site's id.
    /// <para>
    /// With no default site yet, the declared default (<see cref="SiteDeclarations.Merge"/>) becomes it, else one is
    /// generated ("Default site"). A default site the database already has is kept: a site's id never changes, so a
    /// declared default with another id is ignored with a warning when no declaration names the existing one.
    /// </para>
    /// <para>
    /// Every other declared site is created, or gets the declaration's name, host names and languages. All sites share
    /// one default language, so a declaration with another one is skipped with a warning.
    /// </para>
    /// Two hosts booting one database at once race on the site's key or the default-site index; the loser reads the
    /// winner's site.
    /// </summary>
    Task<Guid> EnsureSitesAsync(IReadOnlyList<SiteDefinition> declared, CancellationToken ct = default);

    /// <summary>
    /// Sets (or, with null, clears) site <paramref name="siteId"/>'s default page layout. Returns false when the site does
    /// not exist; an unchanged value writes nothing. The caller checks that the node is a page layout.
    /// </summary>
    Task<bool> SetDefaultPageLayoutAsync(Guid siteId, Guid? pageLayoutNodeId, CancellationToken ct = default);

    /// <summary>
    /// Sets (or, with null, clears) the site's public and admin themes. Each new name must be installed and support its
    /// side; one the site has already is kept as it is. Returns false and a reason when a new name is refused or the site
    /// does not exist. The change is copied to the tenant's database.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> SetThemesAsync(
        Guid siteId, string? publicTheme, string? adminTheme, CancellationToken ct = default);

    /// <summary>The ids of the current tenant's sites whose default page layout is <paramref name="pageLayoutNodeId"/>.</summary>
    Task<IReadOnlyList<Guid>> GetSitesUsingDefaultPageLayoutAsync(Guid pageLayoutNodeId, CancellationToken ct = default);

    /// <summary>Makes <paramref name="siteId"/> the default site; false when it does not exist.</summary>
    Task<bool> SetDefaultAsync(Guid siteId, CancellationToken ct = default);

    /// <summary>Deletes a non-default site that has no content nodes; refused with a reason when it still has content.</summary>
    Task<(bool Success, string? ErrorMessage)> DeleteAsync(Guid siteId, CancellationToken ct = default);

    /// <summary>
    /// Deletes a non-default site; with <paramref name="deleteContent"/> together with everything in it, for good, else
    /// refused with a reason when it still has content.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> DeleteAsync(Guid siteId, bool deleteContent, CancellationToken ct = default);

    /// <summary>
    /// Creates a concrete site (not the default) from a full definition, syncing host names, cultures and settings, and
    /// prepares it (<see cref="ISitePreparer"/>), so it serves its Home and admin pages at once.
    /// </summary>
    Task<SiteInfo?> CreateAsync(SiteDefinition declaration, CancellationToken ct = default);

    /// <summary>Renames a site; false when it does not exist or the name is blank.</summary>
    Task<bool> RenameAsync(Guid siteId, string name, CancellationToken ct = default);
}
