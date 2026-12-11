using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Tests;

/// <summary>Contexts with a site context, so the <see cref="CmsQueryFilters.Site"/> filter is on.</summary>
internal static class SiteContexts
{
    /// <summary>A context over <paramref name="db"/> scoped to <paramref name="siteId"/> (null: a site context with no site).</summary>
    public static CmsDbContext Cms(string db, Guid? siteId) =>
        new(new DbContextOptionsBuilder<CmsDbContext>()
                .UseInMemoryDatabase(db)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options,
            siteContext: new TestSiteContext(siteId));
}
