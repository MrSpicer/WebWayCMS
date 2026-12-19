namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// The site the current work (a request, or an <see cref="ISiteScope"/>) reads and writes. The <c>Site</c> query
/// filter on <see cref="DbContexts.CmsDbContext"/> scopes content and route reads to it, and a new node or route row
/// is stamped with it. A singleton that answers per call (<see cref="HostSiteContext"/>), so singletons may use it but
/// must never keep what it returned.
/// </summary>
public interface ISiteContext
{
    /// <summary>
    /// The current site, or null when there is none to read: no site exists yet, or the work declared itself site-less
    /// (<see cref="ISiteScope.UseNoSite"/>).
    /// </summary>
    Guid? SiteId { get; }

    /// <summary>The current site's enabled cultures, ordered (the default first); empty when none are enabled.</summary>
    IReadOnlyList<SiteCultureInfo> Cultures => [];
}
