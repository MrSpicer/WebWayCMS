namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Process-wide knowledge of the sites (a singleton). Sites change only at boot today (<see cref="ISiteService.EnsureDefaultSiteAsync"/>),
/// so the default site's id is memoized once one exists.
/// </summary>
public interface ISiteRegistry
{
    /// <summary>The default site's id, read from the database on first use; null while there is none.</summary>
    Guid? DefaultSiteId { get; }

    /// <summary>Records the default site's id (the boot step calls it once it has ensured the site).</summary>
    void SetDefaultSite(Guid siteId);
}
