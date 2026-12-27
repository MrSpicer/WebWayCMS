using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.RecycleBin;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Mcp.Tests;

/// <summary>Builds the content toolsets over the real content operations, from a test's handlers and doubles.</summary>
internal static class Toolsets
{
    public static ContentToolset Content(
        IAdminHandlerRegistry registry, IEnumerable<IAdminCrudHandler> handlers, IMcpCaller caller,
        ContentRelationRegistry? relations = null, IContentTypeRegistry? contentTypes = null,
        IContentTypeRegistrationService? registrations = null, IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null, IItemPermissions? items = null, IContentFieldAccess? fields = null,
        IPermissionService? permissions = null)
        => new(new ContentOperationService(
            registry == null ? null! : new RegistryOf(registry, handlers), relations, contentTypes, registrations, lifecycle, variantScope,
            items: items, fields: fields, permissions: permissions), caller);

    public static VersionToolset Versions(
        IAdminHandlerRegistry registry, IMcpCaller caller, IContentLifecycle? lifecycle = null,
        IItemPermissions? items = null, IContentFieldAccess? fields = null)
        => new(new ContentOperationService(registry, lifecycle: lifecycle, items: items, fields: fields), caller);

    public static ChildContentToolset Children(
        IAdminHandlerRegistry registry, ContentRelationRegistry relations, IMcpCaller caller, IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null, IItemPermissions? items = null, IContentFieldAccess? fields = null)
        => new(new ContentOperationService(
            registry, relations, lifecycle: lifecycle, variantScope: variantScope, items: items, fields: fields), caller);

    public static RecycleBinToolset RecycleBin(IRecycleBinService bin, IMcpCaller caller, IPermissionService? permissions = null)
        => new(new ContentOperationService(NSubstitute.Substitute.For<IAdminHandlerRegistry>(), permissions: permissions, bin: bin), caller);

    /// <summary>A test's registry, listing the handlers the test names.</summary>
    private sealed class RegistryOf(IAdminHandlerRegistry registry, IEnumerable<IAdminCrudHandler> handlers) : IAdminHandlerRegistry
    {
        public IAdminCrudHandler? GetHandler(string contentType) => registry.GetHandler(contentType);

        public IReadOnlyCollection<IAdminCrudHandler> All { get; } = handlers.ToList();
    }
}
