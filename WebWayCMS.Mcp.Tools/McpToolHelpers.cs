using System.Reflection;
using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

using ModelContextProtocol;

using WebWayCMS.Attributes;
using WebWayCMS.Content;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Mcp;

/// <summary>
/// Shared helpers for the MCP toolsets: handler resolution that mirrors
/// <c>AdminContentController</c>'s guards, JSON field binding, and reflection over
/// <c>[FormProperty]</c> metadata.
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
        var normalized = string.IsNullOrWhiteSpace(culture) ? string.Empty : SiteCultures.Normalize(culture);
        if (normalized == null)
            throw new McpException($"'{culture}' is not a valid culture tag.");

        var resolved = SiteCultures.ResolveVariantCulture(normalized, site?.Cultures);
        if (resolved == null)
            throw new McpException($"'{culture}' is not an enabled culture of this site.");

        var normalizedSegment = ContentSegments.Normalize(segment);
        if (normalizedSegment == null)
            throw new McpException($"The segment '{segment}' is too long (maximum {ContentSegments.MaxLength} characters).");
        if (!ContentVariantAxes.IsKnownSegment(normalizedSegment, axes, scope))
            throw new McpException($"'{segment}' is not a known segment.");

        return new ContentVariant(resolved, normalizedSegment);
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
    public static async Task<object?> GetUpsertForVariantAsync(
        IAdminCrudHandler handler, Guid id, IContentVariantScope? scope, IQueryCollection query, CancellationToken ct)
    {
        var model = await handler.GetUpsertViewModelAsync(id, query, ct);
        if (model != null || scope == null || scope.Current == ContentVariant.Default)
            return model;

        using (scope.Use(ContentVariant.Default))
            return await handler.GetUpsertViewModelAsync(id, query, ct);
    }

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
    {
        var decision = lifecycle == null
            ? null
            : await lifecycle.AuthorizeAsync(new ContentOperation(action, handler.ContentType, nodeId), ct);
        if (decision is { Allowed: true })
            return;
        // A draft that still needs approval, or an item in the recycle bin, is told so, not reported as a missing permission.
        if (decision?.Reason is PermissionLifecycleGuard.ApprovalRequiredMessage or RecycleBinLifecycleGuard.InBinMessage)
            throw new McpException(decision.Reason);
        throw new McpException(action switch
        {
            ContentLifecycleAction.Publish or ContentLifecycleAction.Unpublish
                => $"You do not have permission to publish '{handler.ContentType}' content.",
            ContentLifecycleAction.Submit or ContentLifecycleAction.Approve or ContentLifecycleAction.Reject
                => $"You do not have permission to {action.ToString().ToLowerInvariant()} '{handler.ContentType}' content.",
            _ => $"You do not have permission to change '{handler.ContentType}' content.",
        });
    }

    /// <summary>Refuses the call unless the caller holds the named <paramref name="permission"/> on the current site.</summary>
    public static async Task RequirePermissionAsync(
        IMcpCaller caller, IPermissionService? permissions, string permission, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (permissions == null
            || !(await permissions.CheckAsync(PermissionSubject.From(caller.User), new PermissionRequest(permission), ct)).Allowed)
            throw new McpException($"This action requires the '{permission}' permission.");
    }

    /// <summary>
    /// Refuses a read of a type that is not content (CMS routes, form components) unless the caller may view the type.
    /// Without the service (unit tests) every read is allowed.
    /// </summary>
    public static async Task RequireTypeViewAsync(
        IMcpCaller caller, IPermissionService? permissions, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (permissions != null
            && !(await permissions.CheckAsync(PermissionSubject.From(caller.User),
                new PermissionRequest(ContentPermissions.View) { ContentType = contentType }, ct)).Allowed)
            throw new McpException($"This action requires the '{ContentPermissions.View}' permission on '{contentType}'.");
    }

    /// <summary>
    /// Refuses a read of a content type's form (its fields, no item) unless the caller may view or create items of the type,
    /// at least their own. Without the service (unit tests) every read is allowed.
    /// </summary>
    public static async Task RequireTypeFormAsync(
        IMcpCaller caller, IPermissionService? permissions, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (permissions == null)
            return;
        var subject = PermissionSubject.From(caller.User);
        foreach (var permission in new[] { ContentPermissions.View, ContentPermissions.Create })
            if ((await permissions.CheckAsync(subject,
                new PermissionRequest(permission) { ContentType = contentType, CreatedBy = subject.UserId }, ct)).Allowed)
                return;
        throw new McpException(
            $"This action requires the '{ContentPermissions.View}' or '{ContentPermissions.Create}' permission on '{contentType}'.");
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
        if (items != null && !await items.AllowsAsync(caller.User, ContentPermissions.View, nodeId, ct: ct))
            throw new McpException($"No '{contentType}' item found with id '{nodeId}'.");
    }

    /// <summary>
    /// Refuses a read of the version <paramref name="versionId"/> the caller may not view, as if it did not exist; else
    /// the version's item (null without the service, in unit tests, where every read is allowed).
    /// </summary>
    public static async Task<Guid?> RequireVersionViewAsync(
        IMcpCaller caller, IItemPermissions? items, Guid versionId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (items == null)
            return null;
        if (!await items.AllowsVersionAsync(caller.User, ContentPermissions.View, versionId, ct))
            throw new McpException($"No version found with id '{versionId}'.");
        return await items.NodeOfVersionAsync(versionId, ct);
    }

    /// <summary>
    /// <paramref name="form"/> with the fields the caller may not view emptied (their type's default) and the settings of its
    /// component they may not view left out, so a read never sends them. Without the service (unit tests) it is returned as
    /// it is.
    /// </summary>
    public static async Task<object> HideFieldsAsync(
        IContentFieldAccess? fields, string contentType, Guid? nodeId, object form, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (fields == null)
            return form;
        var access = await fields.ForFormAsync(contentType, nodeId, form.GetType(), ct);
        foreach (var name in access.Hidden)
        {
            var property = form.GetType().GetProperty(name)!;
            if (property.CanWrite)
                property.SetValue(form, property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null);
        }
        await fields.HideSettingsAsync(contentType, nodeId, form, ct);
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
    public static object? Unwrap(IActionResult result) => result switch
    {
        JsonResult jr => jr.Value,
        ObjectResult or => or.Value,
        _ => null,
    };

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
    {
        var fields = new List<McpFieldInfo>();
        var relations = RelationProperties.Describe(upsertViewModel.GetType());

        foreach (var prop in upsertViewModel.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            // A [ContentRelation] is a form field on its own (it implies the entity picker).
            var form = prop.GetCustomAttribute<FormPropertyAttribute>();
            var relation = relations.FirstOrDefault(r => r.Property.Name == prop.Name);
            if ((form == null && relation == null) || form?.EditorType == EditorType.Hidden)
                continue;

            var required = form?.IsRequired == true
                || relation?.Attribute.Required == true
                || prop.GetCustomAttribute<System.ComponentModel.DataAnnotations.RequiredAttribute>() != null;

            fields.Add(new McpFieldInfo(
                Name: JsonNamingPolicy.CamelCase.ConvertName(prop.Name),
                Label: string.IsNullOrEmpty(form?.Label) ? prop.Name : form.Label,
                EditorType: relation != null && (form == null || form.EditorType == EditorType.Text)
                    ? nameof(EditorType.Guid)
                    : form!.EditorType.ToString(),
                Required: required,
                HelpText: string.IsNullOrEmpty(form?.HelpText) ? null : form.HelpText,
                Order: form?.Order ?? 0,
                Relation: relation == null
                    ? null
                    : new McpRelationDescription(
                        JsonNamingPolicy.CamelCase.ConvertName(relation.Attribute.Kind.ToString()),
                        relation.Attribute.TargetContentType,
                        relation.IsMany,
                        relation.Attribute.Required)));
        }

        return fields.OrderBy(f => f.Order).ToList();
    }
}