using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Tests;

/// <summary>Contexts with a site context, so the <see cref="CmsQueryFilters.Site"/> filter is on.</summary>
internal static class SiteContexts
{
    /// <summary>A context over <paramref name="db"/> scoped to <paramref name="siteId"/> (null: a site context with no site).</summary>
    public static CmsDbContext Cms(string db, Guid? siteId, params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<CmsDbContext>()
                .UseInMemoryDatabase(db)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
                .AddInterceptors(interceptors)
                .Options,
            ModuleModelExtension.Content,
            siteContext: new TestSiteContext(siteId));
}
