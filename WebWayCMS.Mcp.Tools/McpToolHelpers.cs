using System.Runtime.ExceptionServices;
using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

using ModelContextProtocol;

using WebWayCMS.Content;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Mcp;

/// <summary>
/// Shared helpers for MCP toolsets: the checks of <see cref="ContentOperationRules"/> and the answers of
/// <see cref="IContentOperations"/>, with a refusal thrown as a protocol error.
/// </summary>
public static class McpToolHelpers
{
    /// <summary>An empty query collection for handler calls that take request query state.</summary>
    public static IQueryCollection EmptyQuery { get; } =
        new QueryCollection(new Dictionary<string, StringValues>());

    /// <summary>
    /// The write variant the optional <paramref name="culture"/>/<paramref name="segment"/> arguments select. An
    /// empty culture is the site's default culture; an invalid BCP 47 tag, or a tag the site has not enabled, is a
    /// protocol error. <paramref name="site"/> is the current site when known: its default culture's tag maps to the
    /// bare default variant, and any other tag must be one of its enabled cultures.
    /// </summary>
    public static ContentVariant ToVariant(
        string? culture, string? segment, ISiteContext? site = null,
        IEnumerable<IContentVariantAxis>? axes = null, IContentVariantScope? scope = null)
    {
        var (variant, error) = ContentOperationRules.ToVariant(culture, segment, site, axes, scope);
        Require(error);
        return variant;
    }

    /// <summary>
    /// Opens <paramref name="variant"/> as the ambient write (and read) variant for the duration of a tool call; a
    /// null result for the default variant (nothing to scope) or when no scope is registered (unit tests).
    /// </summary>
    public static IDisposable? UseVariant(
        IContentVariantScope? scope, string? culture, string? segment, ISiteContext? site = null,
        IEnumerable<IContentVariantAxis>? axes = null)
    {
        if (scope == null)
            return null;
        var variant = ToVariant(culture, segment, site, axes, scope);
        return variant == ContentVariant.Default ? null : scope.Use(variant);
    }

    /// <summary>
    /// The upsert view model an update tool edits: the selected variant's, or the default variant's as the starting
    /// point when that variant has no draft yet (the save then starts the translation). Null when the item does not
    /// exist at all.
    /// </summary>
    public static Task<object?> GetUpsertForVariantAsync(
        IAdminCrudHandler handler, Guid id, IContentVariantScope? scope, IQueryCollection query, CancellationToken ct)
        => ContentOperationRules.GetUpsertForVariantAsync(handler, id, scope, query, ct);

    /// <summary>
    /// Deletes only one non-default variant of an item (a translation) instead of the whole item; a protocol error
    /// when the variant does not exist, is live, or the type does not support variants.
    /// </summary>
    public static async Task<McpDeleteResult> DeleteVariantAsync(
        IAdminCrudHandler handler, Guid id, ContentVariant variant, CancellationToken ct)
    {
        var result = await handler.DeleteVariantAsync(id, variant.Culture, variant.Segment, ct);
        if (!result.Success)
            throw new McpException(result.ErrorMessage ?? "The variant could not be deleted.");
        return new McpDeleteResult(true);
    }

    /// <summary>Resolves a content handler or throws a protocol error if none is registered.</summary>
    public static IAdminCrudHandler ResolveHandler(IAdminHandlerRegistry registry, string contentType)
    {
        var handler = registry.GetHandler(contentType);
        if (handler == null)
            throw new McpException($"No content type '{contentType}' is registered.");
        return handler;
    }

    /// <summary>Resolves a content handler that keeps version history, or throws a protocol error.</summary>
    public static IAdminCrudHandler ResolveVersioned(IAdminHandlerRegistry registry, string contentType)
    {
        var handler = ResolveHandler(registry, contentType);
        if (!handler.SupportsVersionHistory)
            throw new McpException($"Content type '{contentType}' does not support version history.");
        return handler;
    }

    /// <summary>
    /// Restores a historical version in one step, refused as stale when <paramref name="expectedVersionNumber"/>
    /// is given and the item has moved past it; a version that does not exist is a protocol error. Shared by
    /// <c>restore_version</c> and <c>restore_child_version</c>.
    /// </summary>
    public static async Task<AdminSaveResult> RestoreVersionAsync(
        IAdminCrudHandler handler, Guid versionId, int? expectedVersionNumber, CancellationToken ct)
    {
        var result = expectedVersionNumber.HasValue
            ? await handler.RestoreVersionAsync(versionId, expectedVersionNumber, ct)
            : await handler.RestoreVersionAsync(versionId, ct);
        if (!result.Success && result.ErrorMessage == IAdminCrudHandler.VersionNotFoundMessage)
            throw new McpException($"No version found with id '{versionId}'.");
        return result;
    }

    /// <summary>
    /// Refuses the call unless the content lifecycle guards allow the caller <paramref name="action"/> on the
    /// handler's type (the rule <c>AdminContentController</c> applies). Without a gate (unit tests) it refuses, as the
    /// gate refuses with no guard.
    /// </summary>
    public static async Task RequireAsync(
        IAdminCrudHandler handler, ContentLifecycleAction action, Guid? nodeId, IMcpCaller caller,
        IContentLifecycle? lifecycle, CancellationToken ct = default)
        => Require(await ContentOperationRules.RefuseAsync(handler, new ContentOperation(action, handler.ContentType, nodeId), lifecycle, ct));

    /// <summary>Refuses the call unless the caller holds the named <paramref name="permission"/> on the current site.</summary>
    public static async Task RequirePermissionAsync(
        IMcpCaller caller, IPermissionService? permissions, string permission, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Require(await ContentOperationRules.RefusePermissionAsync(caller.User, permissions, permission, ct));
    }

    /// <summary>
    /// Refuses a read of a type that is not content (CMS routes, form components) unless the caller may view the type.
    /// Without the service (unit tests) every read is allowed.
    /// </summary>
    public static async Task RequireTypeViewAsync(
        IMcpCaller caller, IPermissionService? permissions, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Require(await ContentOperationRules.RefuseTypeViewAsync(caller.User, permissions, contentType, ct));
    }

    /// <summary>
    /// Refuses a read of a content type's form (its fields, no item) unless the caller may view or create items of the type,
    /// at least their own. Without the service (unit tests) every read is allowed.
    /// </summary>
    public static async Task RequireTypeFormAsync(
        IMcpCaller caller, IPermissionService? permissions, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Require(await ContentOperationRules.RefuseTypeFormAsync(caller.User, permissions, contentType, ct));
    }

    /// <summary>Refuses the call unless the caller holds the content <paramref name="permission"/> on <paramref name="nodeId"/>.</summary>
    public static async Task RequireOnItemAsync(
        IMcpCaller caller, IItemPermissions? items, string permission, Guid nodeId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (items == null || !await items.AllowsAsync(caller.User, permission, nodeId, ct: ct))
            throw new McpException($"This action requires the '{permission}' permission on '{nodeId}'.");
    }

    /// <summary>
    /// Refuses a read of <paramref name="nodeId"/> the caller may not view, as if the item did not exist (the message a
    /// missing item gives). Without the service (unit tests) every read is allowed.
    /// </summary>
    public static async Task RequireViewAsync(
        IMcpCaller caller, IItemPermissions? items, string contentType, Guid nodeId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Require(await ContentOperationRules.RefuseViewAsync(caller.User, items, contentType, nodeId, ct));
    }

    /// <summary>
    /// Refuses a read of the version <paramref name="versionId"/> the caller may not view, as if it did not exist; else
    /// the version's item (null without the service, in unit tests, where every read is allowed).
    /// </summary>
    public static async Task<Guid?> RequireVersionViewAsync(
        IMcpCaller caller, IItemPermissions? items, Guid versionId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var (node, error) = await ContentOperationRules.VersionNodeAsync(caller.User, items, versionId, ct);
        Require(error);
        return node;
    }

    /// <summary>
    /// <paramref name="form"/> with the fields the caller may not view emptied (their type's default) and the settings of its
    /// component they may not view left out, so a read never sends them. Without the service (unit tests) it is returned as
    /// it is.
    /// </summary>
    public static async Task<object> HideFieldsAsync(
        IContentFieldAccess? fields, string contentType, Guid? nodeId, object form, CancellationToken ct = default)
    {
        await ContentOperationRules.HideFieldsAsync(fields, contentType, nodeId, form, ct);
        return form;
    }

    /// <summary>
    /// A version delete's outcome: deleted, or not deleted for the ordinary reason (the latest version is
    /// always kept), as <c>deleted: false</c>; any other refusal (e.g. the version is part of page
    /// history) is a protocol error carrying the reason.
    /// </summary>
    public static McpDeleteResult DeleteResult((bool Success, string? ErrorMessage) result)
    {
        if (!result.Success && result.ErrorMessage != IAdminCrudHandler.VersionNotDeletedMessage)
            throw new McpException(result.ErrorMessage ?? "The version could not be deleted.");
        return new McpDeleteResult(result.Success);
    }

    /// <summary>Extracts the payload value from a handler registry <see cref="IActionResult"/>.</summary>
    public static object? Unwrap(IActionResult result) => ContentOperationService.Unwrap(result);

    /// <summary>
    /// Produces a new instance of <paramref name="baseModel"/>'s type with the supplied
    /// <paramref name="fields"/> overlaid on top. Serializing then deserializing handles
    /// <c>init</c>-only view-model properties and allows partial updates. A non-object payload or a
    /// field name the model does not have (a typo) is a protocol error, never a silent no-op.
    /// </summary>
    public static object Merge(object baseModel, JsonElement fields)
    {
        var (model, error) = ContentFieldMerger.TryMerge(baseModel, fields);
        return model ?? throw new McpException(error!);
    }

    /// <summary>
    /// Reflects the editable, non-hidden <c>[FormProperty]</c> and <c>[ContentRelation]</c> fields of a
    /// content type's upsert view model, using camelCase names that match <see cref="Merge"/>'s binding
    /// contract. A relation field carries its <see cref="McpRelationDescription"/>.
    /// </summary>
    public static IReadOnlyList<McpFieldInfo> DescribeFields(object upsertViewModel)
        => ToFields(ContentOperationRules.DescribeFields(upsertViewModel));

    /// <summary>The fields as the MCP tools report them.</summary>
    public static IReadOnlyList<McpFieldInfo> ToFields(IEnumerable<ContentFieldInfo> fields)
        => fields.Select(f => new McpFieldInfo(f.Name, f.Label, f.EditorType, f.Required, f.HelpText, f.Order,
            f.Relation == null ? null : new McpRelationDescription(f.Relation.Kind, f.Relation.Target, f.Relation.Many, f.Relation.Required))).ToList();

    /// <summary>
    /// A content operation's answer as a tool gives it: the value, also when it is a write the handler refused (the result
    /// says so); any other refusal is a protocol error with its message.
    /// </summary>
    public static T Answer<T>(ContentOperationResult<T> result) where T : class
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Value == null)
            Require(result.Error);
        return result.Value!;
    }

    /// <summary>Throws <paramref name="error"/>, when there is one, as a protocol error.</summary>
    public static void Require(ContentOperationError? error)
    {
        if (error?.Cause != null)
            ExceptionDispatchInfo.Throw(error.Cause);
        if (error != null)
            throw new McpException(error.Message);
    }
}
