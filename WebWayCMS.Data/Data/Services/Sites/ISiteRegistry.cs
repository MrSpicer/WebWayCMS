namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Process-wide knowledge of the sites (a singleton). Sites change only at boot today (<see cref="ISiteService.EnsureDefaultSiteAsync"/>),
/// so the default site's id and its enabled cultures are memoized once they exist.
/// </summary>
public interface ISiteRegistry
{
    /// <summary>The default site's id, read from the database on first use; null while there is none.</summary>
    Guid? DefaultSiteId { get; }

    /// <summary>
    /// The current site's enabled cultures, ordered (the default first), read from the database on first use; empty
    /// while there are none (a default-only site behaves as before variants).
    /// </summary>
    IReadOnlyList<SiteCultureInfo> Cultures { get; }

    /// <summary>Records the default site's id (the boot step calls it once it has ensured the site).</summary>
    void SetDefaultSite(Guid siteId);

    /// <summary>Records the default site's enabled cultures (the boot step calls it after syncing them).</summary>
    void SetCultures(IReadOnlyList<SiteCultureInfo> cultures);
}
