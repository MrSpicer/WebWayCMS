using System.ComponentModel;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for the version history of top-level content types. Mirrors the version routes on
/// <c>AdminContentController</c>, including the <c>SupportsVersionHistory</c> guard.
/// </summary>
[McpServerToolType]
public sealed class VersionToolset
{
    private readonly IAdminHandlerRegistry _registry;
    private readonly IMcpCaller _caller;
    private readonly IContentLifecycle? _lifecycle;
    private readonly IContentVariantScope? _variantScope;
    private readonly ISiteContext? _siteContext;
    private readonly IEnumerable<IContentVariantAxis>? _variantAxes;
    private readonly IItemPermissions? _items;
    private readonly IContentFieldAccess? _fields;

    /// <param name="items">Refuses reads of items the caller may not view; none (unit tests) refuses none.</param>
    /// <param name="fields">Empties the fields the caller may not view; none (unit tests) empties none.</param>
    public VersionToolset(
        IAdminHandlerRegistry registry, IMcpCaller caller, IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null, ISiteContext? siteContext = null,
        IEnumerable<IContentVariantAxis>? variantAxes = null,
        IItemPermissions? items = null, IContentFieldAccess? fields = null)
    {
        _items = items;
        _fields = fields;
        _lifecycle = lifecycle;
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _variantScope = variantScope;
        _siteContext = siteContext;
        _variantAxes = variantAxes;
    }

    private IAdminCrudHandler ResolveVersioned(string contentType) => McpToolHelpers.ResolveVersioned(_registry, contentType);

    [McpServerTool(Name = "list_versions", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the version history for a content item, identified by its nodeId (shared across all versions).")]
    public async Task<VersionHistoryViewModel> ListVersions(
        [Description("The content type.")] string contentType,
        [Description("The nodeId shared by every version of the item.")] Guid nodeId,
        [Description("Optional: the variant culture whose history to list; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = ResolveVersioned(contentType);
        await McpToolHelpers.RequireViewAsync(_caller, _items, contentType, nodeId, ct);
        var vm = await handler.GetVersionHistoryViewModelAsync(nodeId, ct);
        if (vm == null)
            throw new McpException($"No version history found for nodeId '{nodeId}'.");
        // The selected variant's history (its version numbers count up separately from the other languages').
        vm.RestrictToVariant(McpToolHelpers.ToVariant(culture, segment, _siteContext, _variantAxes, _variantScope));
        return vm;
    }

    [McpServerTool(Name = "get_version", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the editable view model for a single historical version, identified by that version's id.")]
    public async Task<object> GetVersion(
        [Description("The content type.")] string contentType,
        [Description("The id of the historical version.")] Guid versionId,
        [Description("Optional: the variant culture; a version id already names its variant when omitted.")] string? culture = null,
        [Description("Optional: the variant segment.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = ResolveVersioned(contentType);
        var node = await McpToolHelpers.RequireVersionViewAsync(_caller, _items, versionId, ct);
        var vm = await handler.GetRestoreVersionViewModelAsync(versionId, ct);
        if (vm == null)
            throw new McpException($"No version found with id '{versionId}'.");
        return await McpToolHelpers.HideFieldsAsync(_fields, handler.ContentType, node, vm, ct);
    }

    [McpServerTool(Name = "restore_version", Destructive = false, OpenWorld = false)]
    [Description("Restores a historical version as a new draft of the item in a single step. The new version is attributed to your token's user.")]
    public async Task<AdminSaveResult> RestoreVersion(
        [Description("The content type.")] string contentType,
        [Description("The id of the historical version to restore.")] Guid versionId,
        [Description("Optional: the item's current version number as you last read it; the restore is refused if it has changed since.")] int? expectedVersionNumber = null,
        [Description("Optional: the variant culture; the version id already names its variant when omitted.")] string? culture = null,
        [Description("Optional: the variant segment.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = ResolveVersioned(contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.Restore, null, _caller, _lifecycle, ct);
        return await McpToolHelpers.RestoreVersionAsync(handler, versionId, expectedVersionNumber, ct);
    }

    [McpServerTool(Name = "delete_version", OpenWorld = false)] // Destructive left at its true default: permanently deletes a version
    [Description("Permanently deletes a single historical version by its id. The latest version is never deleted (deleted: false). A page version that is part of a page history entry is refused with an error naming the entry; delete that entry first (delete_page_history_entry).")]
    public async Task<McpDeleteResult> DeleteVersion(
        [Description("The content type.")] string contentType,
        [Description("The id of the version to delete.")] Guid versionId,
        [Description("Optional: the variant culture; a version id already names its variant when omitted.")] string? culture = null,
        [Description("Optional: the variant segment.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = ResolveVersioned(contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.DeleteVersion, null, _caller, _lifecycle, ct);
        return McpToolHelpers.DeleteResult(await handler.TryDeleteVersionAsync(versionId, ct));
    }
}
