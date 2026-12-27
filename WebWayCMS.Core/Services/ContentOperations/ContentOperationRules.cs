using System.Reflection;
using System.Security.Claims;
using System.Text.Json;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>
/// The checks around the admin handlers that every caller outside the admin screens needs: which variant is meant, whether the
/// caller may do or view something, and which fields to leave out. Each returns the refusal, or null to go ahead.
/// </summary>
public static class ContentOperationRules
{
    /// <summary>
    /// The variant <paramref name="culture"/>/<paramref name="segment"/> select. An empty culture is the site's default
    /// culture; an invalid BCP 47 tag, or a tag the site has not enabled, is an error. <paramref name="site"/> is the current
    /// site when known: its default culture's tag maps to the bare default variant.
    /// </summary>
    public static (ContentVariant Variant, ContentOperationError? Error) ToVariant(
        string? culture, string? segment, ISiteContext? site, IEnumerable<IContentVariantAxis>? axes, IContentVariantScope? scope)
    {
        var normalized = string.IsNullOrWhiteSpace(culture) ? string.Empty : SiteCultures.Normalize(culture);
        if (normalized == null)
            return Invalid($"'{culture}' is not a valid culture tag.");

        var resolved = SiteCultures.ResolveVariantCulture(normalized, site?.Cultures);
        if (resolved == null)
            return Invalid($"'{culture}' is not an enabled culture of this site.");

        var normalizedSegment = ContentSegments.Normalize(segment);
        if (normalizedSegment == null)
            return Invalid($"The segment '{segment}' is too long (maximum {ContentSegments.MaxLength} characters).");
        if (!ContentVariantAxes.IsKnownSegment(normalizedSegment, axes, scope))
            return Invalid($"'{segment}' is not a known segment.");

        return (new ContentVariant(resolved, normalizedSegment), null);

        static (ContentVariant, ContentOperationError?) Invalid(string message)
            => (default, new ContentOperationError(ContentFailureKind.Invalid, message));
    }

    /// <summary>
    /// The refusal unless the lifecycle guards allow <paramref name="operation"/>, which is on <paramref name="handler"/>'s
    /// type. Without a gate it refuses, as the gate refuses with no guard.
    /// </summary>
    public static async Task<ContentOperationError?> RefuseAsync(
        IAdminCrudHandler handler, ContentOperation operation, IContentLifecycle? lifecycle, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var decision = lifecycle == null ? null : await lifecycle.AuthorizeAsync(operation, ct);
        if (decision is { Allowed: true })
            return null;
        // A draft that still needs approval, or an item in the recycle bin, is told so, not reported as a missing permission.
        if (ContentFailures.IsAboutState(decision?.Reason))
            return new ContentOperationError(ContentFailureKind.Refused, decision!.Reason!);
        return Forbidden(operation.Action switch
        {
            ContentLifecycleAction.Publish or ContentLifecycleAction.Unpublish
                => $"You do not have permission to publish '{handler.ContentType}' content.",
            ContentLifecycleAction.Submit or ContentLifecycleAction.Approve or ContentLifecycleAction.Reject
                => $"You do not have permission to {operation.Action.ToString().ToLowerInvariant()} '{handler.ContentType}' content.",
            _ => $"You do not have permission to change '{handler.ContentType}' content.",
        });
    }

    /// <summary>The refusal unless <paramref name="user"/> holds the named <paramref name="permission"/> on the current site.</summary>
    public static async Task<ContentOperationError?> RefusePermissionAsync(
        ClaimsPrincipal? user, IPermissionService? permissions, string permission, CancellationToken ct = default)
        => permissions != null
           && (await permissions.CheckAsync(PermissionSubject.From(user), new PermissionRequest(permission), ct)).Allowed
            ? null
            : Forbidden($"This action requires the '{permission}' permission.");

    /// <summary>
    /// The refusal of a read of a type that is not content (CMS routes, form components) unless the user may view the type.
    /// Without the service every read is allowed.
    /// </summary>
    public static async Task<ContentOperationError?> RefuseTypeViewAsync(
        ClaimsPrincipal? user, IPermissionService? permissions, string contentType, CancellationToken ct = default)
        => permissions == null
           || (await permissions.CheckAsync(PermissionSubject.From(user),
               new PermissionRequest(ContentPermissions.View) { ContentType = contentType }, ct)).Allowed
            ? null
            : Forbidden($"This action requires the '{ContentPermissions.View}' permission on '{contentType}'.");

    /// <summary>
    /// The refusal of a read of a content type's form (its fields, no item) unless the user may view or create items of the
    /// type, at least their own. Without the service every read is allowed.
    /// </summary>
    public static async Task<ContentOperationError?> RefuseTypeFormAsync(
        ClaimsPrincipal? user, IPermissionService? permissions, string contentType, CancellationToken ct = default)
    {
        if (permissions == null)
            return null;
        var subject = PermissionSubject.From(user);
        foreach (var permission in new[] { ContentPermissions.View, ContentPermissions.Create })
            if ((await permissions.CheckAsync(subject,
                new PermissionRequest(permission) { ContentType = contentType, CreatedBy = subject.UserId }, ct)).Allowed)
                return null;
        return Forbidden($"This action requires the '{ContentPermissions.View}' or '{ContentPermissions.Create}' permission on '{contentType}'.");
    }

    /// <summary>
    /// The refusal of a read of <paramref name="nodeId"/> the user may not view, as if the item did not exist. Without the
    /// service every read is allowed.
    /// </summary>
    public static async Task<ContentOperationError?> RefuseViewAsync(
        ClaimsPrincipal? user, IItemPermissions? items, string contentType, Guid nodeId, CancellationToken ct = default)
        => items == null || await items.AllowsAsync(user, ContentPermissions.View, nodeId, ct: ct) ? null : ItemNotFound(contentType, nodeId);

    /// <summary>
    /// The refusal of a read of the version <paramref name="versionId"/> the user may not view, as if it did not exist; else
    /// the version's item (null without the service, where every read is allowed).
    /// </summary>
    public static async Task<(Guid? NodeId, ContentOperationError? Error)> VersionNodeAsync(
        ClaimsPrincipal? user, IItemPermissions? items, Guid versionId, CancellationToken ct = default)
    {
        if (items == null)
            return (null, null);
        return await items.AllowsVersionAsync(user, ContentPermissions.View, versionId, ct)
            ? (await items.NodeOfVersionAsync(versionId, ct), null)
            : (null, VersionNotFound(versionId));
    }

    /// <summary>What a missing item, or one the caller may not view, answers.</summary>
    public static ContentOperationError ItemNotFound(string contentType, Guid nodeId)
        => new(ContentFailureKind.NotFound, $"No '{contentType}' item found with id '{nodeId}'.");

    /// <summary>What a missing version, or one the caller may not view, answers.</summary>
    public static ContentOperationError VersionNotFound(Guid versionId)
        => new(ContentFailureKind.NotFound, $"No version found with id '{versionId}'.");

    /// <summary>
    /// Empties the fields of <paramref name="form"/> the current actor may not view (their type's default) and leaves the
    /// settings of its component they may not view out, so a read never sends them. Returns the emptied fields' property
    /// names; none without the service.
    /// </summary>
    public static async Task<IReadOnlyList<string>> HideFieldsAsync(
        IContentFieldAccess? fields, string contentType, Guid? nodeId, object form, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (fields == null)
            return [];
        var access = await fields.ForFormAsync(contentType, nodeId, form.GetType(), ct);
        foreach (var name in access.Hidden)
        {
            var property = form.GetType().GetProperty(name)!;
            if (property.CanWrite)
                property.SetValue(form, property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null);
        }
        await fields.HideSettingsAsync(contentType, nodeId, form, ct);
        return access.Hidden.ToList();
    }

    /// <summary>
    /// The form an update edits: the selected variant's, or the default variant's as the starting point when that variant has
    /// no draft yet (the save then starts the translation). Null when the item does not exist at all.
    /// </summary>
    public static async Task<object?> GetUpsertForVariantAsync(
        IAdminCrudHandler handler, Guid id, IContentVariantScope? scope, Microsoft.AspNetCore.Http.IQueryCollection query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var model = await handler.GetUpsertViewModelAsync(id, query, ct);
        if (model != null || scope == null || scope.Current == ContentVariant.Default)
            return model;

        using (scope.Use(ContentVariant.Default))
            return await handler.GetUpsertViewModelAsync(id, query, ct);
    }

    /// <summary>
    /// The editable, non-hidden <c>[FormProperty]</c> and <c>[ContentRelation]</c> fields of a content type's form, with the
    /// camelCase names a write takes. A relation field carries its <see cref="ContentRelationInfo"/>.
    /// </summary>
    public static IReadOnlyList<ContentFieldInfo> DescribeFields(object upsertViewModel)
    {
        ArgumentNullException.ThrowIfNull(upsertViewModel);
        var fields = new List<ContentFieldInfo>();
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

            fields.Add(new ContentFieldInfo(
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
                    : new ContentRelationInfo(
                        JsonNamingPolicy.CamelCase.ConvertName(relation.Attribute.Kind.ToString()),
                        relation.Attribute.TargetContentType,
                        relation.IsMany,
                        relation.Attribute.Required)));
        }

        return fields.OrderBy(f => f.Order).ToList();
    }

    private static ContentOperationError Forbidden(string message) => new(ContentFailureKind.Forbidden, message);
}
