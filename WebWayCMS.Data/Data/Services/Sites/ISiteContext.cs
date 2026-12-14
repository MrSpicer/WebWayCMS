namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// The site the current scope (a request, or a boot/background scope) reads and writes. The <c>Site</c> query
/// filter on <see cref="DbContexts.CmsDbContext"/> scopes content and route reads to it, and a new node or route row
/// is stamped with it. Today every scope resolves the default site (<see cref="DefaultSiteContext"/>); per-host
/// resolution is a different implementation of this seam.
/// </summary>
public interface ISiteContext
{
    /// <summary>The current site, or null while none exists yet (early boot, before the default site is ensured).</summary>
    Guid? SiteId { get; }

    /// <summary>The current site's enabled cultures, ordered (the default first); empty when none are enabled.</summary>
    IReadOnlyList<SiteCultureInfo> Cultures => [];
}
