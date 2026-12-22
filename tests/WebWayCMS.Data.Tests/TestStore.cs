using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests;

internal static class TestStore
{
    public static ContentStore<T> Create<T>(
        CmsDbContext ctx,
        string contentTypeKey = "test",
        ContentReadMode mode = ContentReadMode.Published,
        IContentReadCache? readCache = null,
        IContentVariantScope? variantScope = null,
        IContentChangeRecorder? recorder = null,
        IContentLifecycle? lifecycle = null,
        InvariantFieldMap? invariants = null,
        IContentReadContext? readContext = null,
        ContentStoreHooks? hooks = null,
        IContentTypeRegistry? contentTypes = null,
        ContentTypeScope scope = ContentTypeScope.Site,
        IContentPermissionFilters? readFilters = null) where T : class, IVersionedContent
        => new(
            ctx,
            readContext ?? new TestReadContext(mode),
            new ChangeSetScope(ctx, new DefaultContentUserContext()),
            new DefaultContentUserContext(),
            contentTypeKey,
            readCache: readCache,
            variantScope: variantScope,
            recorder: recorder,
            lifecycle: lifecycle,
            invariants: invariants,
            hooks: hooks,
            contentTypes: contentTypes,
            scope: scope,
            readFilters: readFilters);
}
