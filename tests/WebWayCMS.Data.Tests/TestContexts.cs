using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Tests;

internal static partial class TestContexts
{
    public static CmsDbContext Cms(string db) =>
        new(Options<CmsDbContext>(db), ModuleModelExtension.Content);

    /// <summary>A context over <paramref name="db"/> with the given save interceptors.</summary>
    public static CmsDbContext Cms(string db, params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(db)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .AddInterceptors(interceptors)
            .Options, ModuleModelExtension.Content);

    /// <summary>A context over <paramref name="db"/> that reports an open transaction.</summary>
    public static CmsDbContext CmsInTransaction(string db) =>
        new InTransactionCmsDbContext(Options<CmsDbContext>(db));

    private static DbContextOptions<T> Options<T>(string db, params IInterceptor[] interceptors) where T : DbContext =>
        new DbContextOptionsBuilder<T>()
            .UseInMemoryDatabase(db)
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .AddInterceptors(interceptors)
            .Options;

    public static string NewDb() => Guid.NewGuid().ToString();
}
