using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

/// <summary>An <see cref="ISiteContext"/> whose current site a test sets.</summary>
internal sealed class TestSiteContext(Guid? siteId) : ISiteContext
{
    public Guid? SiteId { get; set; } = siteId;
}
