using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Content;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.RecycleBin;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>The one implementation of <see cref="IContentOperations"/>, over the admin handlers.</summary>
public sealed partial class ContentOperationService : IContentOperations
{
    private readonly IAdminHandlerRegistry _registry;
    private readonly ContentRelationRegistry? _relations;
    private readonly IContentTypeRegistry? _contentTypes;
    private readonly IContentTypeRegistrationService? _registrations;
    private readonly IContentLifecycle? _lifecycle;
    private readonly IContentVariantScope? _variantScope;
    private readonly ISiteContext? _site;
    private readonly IEnumerable<IContentVariantAxis>? _axes;
    private readonly IItemPermissions? _items;
    private readonly IContentFieldAccess? _fields;
    private readonly IPermissionService? _permissions;
    private readonly IContentPermissionFilters? _filters;
    private readonly IRecycleBinService? _bin;

    /// <param name="lifecycle">The gate every write is checked by first; none (unit tests) refuses every write.</param>
    /// <param name="items">Refuses reads of items the caller may not view; none (unit tests) refuses none.</param>
    /// <param name="fields">Empties the fields the caller may not view; none (unit tests) empties none.</param>
    /// <param name="permissions">Refuses reads of a type that is not content the caller may not view; none (unit tests) refuses none.</param>
    /// <param name="filters">Narrows lists to what the caller may view; none (unit tests) narrows none.</param>
    public ContentOperationService(
        IAdminHandlerRegistry registry,
        ContentRelationRegistry? relations = null,
        IContentTypeRegistry? contentTypes = null,
        IContentTypeRegistrationService? registrations = null,
        IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null,
        ISiteContext? site = null,
        IEnumerable<IContentVariantAxis>? axes = null,
        IItemPermissions? items = null,
        IContentFieldAccess? fields = null,
        IPermissionService? permissions = null,
        IContentPermissionFilters? filters = null,
        IRecycleBinService? bin = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _relations = relations;
        _contentTypes = contentTypes;
        _registrations = registrations;
        _lifecycle = lifecycle;
        _variantScope = variantScope;
        _site = site;
        _axes = axes;
        _items = items;
        _fields = fields;
        _permissions = permissions;
        _filters = filters;
        _bin = bin;
    }

    // ─── types ──────────────────────────────────────────────────────────────

    public IReadOnlyList<ContentTypeInfo> ListTypes()
    {
        var names = _registrations?.GetPublishedByKey() ?? new Dictionary<string, ContentTypeRegistrationDTO>();
        var listed = new List<ContentTypeInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var handler in _registry.All)
        {
            seen.Add(handler.ContentType);
            listed.Add(WithRegistration(
                new ContentTypeInfo(
                    handler.ContentType,
                    names.DisplayNameOr(handler.ContentType, handler.DisplayName),
                    handler.SupportsVersionHistory,
                    handler.SupportsPublishing,
                    ChildTypes(handler.ContentType),
                    handler.RegistryHandler != null,
                    handler.SecondaryApiListKeys)
                {
                    IsContentType = handler.IsContentType,
                },
                names));
        }

        foreach (var descriptor in _contentTypes?.All ?? [])
        {
            if (!seen.Add(descriptor.Key))
                continue;
            listed.Add(WithRegistration(
                new ContentTypeInfo(
                    descriptor.Key,
                    names.DisplayNameOr(descriptor.Key, descriptor.DisplayName ?? ContentTypeDescriptor.DeriveDisplayName(descriptor.ClrType)),
                    SupportsVersionHistory: false,
                    SupportsPublishing: false,
                    ChildTypes(descriptor.Key),
                    HasRegistry: false,
                    SecondaryApiListKeys: [])
                {
                    HasAdminHandler = false,
                },
                names));
        }

        return listed;
    }

    private IReadOnlyList<string> ChildTypes(string contentType)
        => _relations?.GetContainmentsTargeting(contentType)
               .Select(d => d.SourceContentType)
               .Distinct(StringComparer.OrdinalIgnoreCase)
               .ToList()
           ?? [];

    private static ContentTypeInfo WithRegistration(ContentTypeInfo info, IReadOnlyDictionary<string, ContentTypeRegistrationDTO> names)
        => names.TryGetValue(info.ContentType, out var registration)
            ? info with
            {
                PluralDisplayName = registration.PluralDisplayName,
                Description = registration.Description,
                Category = registration.Category,
            }
            : info;

    public async Task<ContentOperationResult<ContentTypeDescription>> DescribeTypeAsync(
        ContentOperationCaller caller, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (_registry.GetHandler(contentType) is not { } handler)
            return UnknownType(contentType);
        if (await ContentOperationRules.RefuseTypeFormAsync(caller.User, _permissions, handler.ContentType, ct) is { } refused)
            return refused;
        return new ContentTypeDescription(
            handler.ContentType, handler.DisplayName, ContentOperationRules.DescribeFields(handler.CreateEmptyUpsertViewModel()));
    }

    public async Task<ContentOperationResult<object>> ListRegistryAsync(
        ContentOperationCaller caller, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var (registry, type, error) = await ResolveRegistryAsync(caller, contentType, ct);
        if (error != null)
            return error;
        var entries = Unwrap(await registry!.GetAllAsync(ct))!;
        if (type == null || entries is not IEnumerable<object> all)
            return Ok(entries);
        var named = all.Select(entry => (Entry: entry, Name: NameOf(entry))).ToList();
        var known = await _fields!.KnownComponentsAsync(type, named.Select(e => e.Name).ToList(), ct);
        return Ok(named.Where(e => known.Contains(e.Name)).Select(e => e.Entry).ToList());
    }

    public async Task<ContentOperationResult<object>> GetRegistryEntryAsync(
        ContentOperationCaller caller, string contentType, string name, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var (registry, type, error) = await ResolveRegistryAsync(caller, contentType, ct);
        if (error != null)
            return error;
        if (type != null && !(await _fields!.KnownComponentsAsync(type, [name], ct)).Contains(name))
            return new ContentOperationError(ContentFailureKind.Forbidden, $"You do not have permission to view or use '{name}'.");
        var answer = await registry!.GetPropertiesAsync(name, ct);
        return new ContentOperationResult<object>
        {
            Value = Unwrap(answer),
            Error = answer is NotFoundResult or NotFoundObjectResult
                ? new ContentOperationError(ContentFailureKind.NotFound, $"The registry of '{contentType}' has no entry '{name}'.")
                : null,
        };
    }

    /// <summary>
    /// The type's registry, and the content type whose items use its entries as their component when the caller's rights are
    /// asked per entry; without one the caller must be able to view the registry's own type.
    /// </summary>
    private async Task<(IAdminRegistryHandler? Registry, string? ItemType, ContentOperationError? Error)> ResolveRegistryAsync(
        ContentOperationCaller caller, string contentType, CancellationToken ct)
    {
        if (_registry.GetHandler(contentType) is not { } handler)
            return (null, null, UnknownType(contentType));
        if (handler.RegistryHandler is not { } registry)
            return (null, null, NotSupported($"Content type '{contentType}' has no registry."));
        if (registry.ItemContentType is { Length: > 0 } type)
            return (registry, _fields == null ? null : type, null);
        return (registry, null, await ContentOperationRules.RefuseTypeViewAsync(caller.User, _permissions, handler.ContentType, ct));
    }

    /// <summary>The payload of a registry handler's answer.</summary>
    public static object? Unwrap(IActionResult result) => result switch
    {
        JsonResult jr => jr.Value,
        ObjectResult or => or.Value,
        _ => null,
    };

    /// <summary>A listed entry's name (every registry lists its entries as <c>{ name, … }</c>).</summary>
    private static string NameOf(object entry) => (string)entry.GetType().GetProperty("name")!.GetValue(entry)!;

    // ─── items ──────────────────────────────────────────────────────────────

    public Task<ContentOperationResult<ContentPage<object>>> ListAsync(
        ContentOperationCaller caller, string contentType, int skip, int take, CancellationToken ct = default)
        => ReadAsync<ContentPage<object>>(caller, async _ =>
        {
            if (_registry.GetHandler(contentType) is not { } handler)
                return UnknownType(contentType);
            if (!handler.IsContentType
                && await ContentOperationRules.RefuseTypeViewAsync(caller.User, _permissions, handler.ContentType, ct) is { } refused)
                return refused;
            return await handler.GetApiListPageAsync(skip, take, ct);
        });

    public Task<ContentOperationResult<ContentPage<object>>> ListSecondaryAsync(
        ContentOperationCaller caller, string contentType, string key, int skip, int take, CancellationToken ct = default)
        => ReadAsync<ContentPage<object>>(caller, async _ =>
        {
            if (_registry.GetHandler(contentType) is not { } handler)
                return UnknownType(contentType);
            if (!handler.IsContentType
                && await ContentOperationRules.RefuseTypeViewAsync(caller.User, _permissions, handler.ContentType, ct) is { } refused)
                return refused;
            if (!handler.SecondaryApiListKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                return handler.SecondaryApiListKeys.Count == 0
                    ? NotSupported($"Content type '{contentType}' exposes no secondary lists.")
                    : new ContentOperationError(ContentFailureKind.NotFound,
                        $"Content type '{contentType}' has no secondary list '{key}'. Valid keys: {string.Join(", ", handler.SecondaryApiListKeys)}.");
            return ContentPage<object>.From(await handler.GetSecondaryApiListAsync(key, ct), skip, take);
        });

    public Task<ContentOperationResult<object>> GetAsync(
        ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => ReadAsync<object>(caller, async _ =>
        {
            if (_registry.GetHandler(contentType) is not { } handler)
                return UnknownType(contentType);
            var refused = handler.IsContentType
                ? await ContentOperationRules.RefuseViewAsync(caller.User, _items, contentType, id, ct)
                : await ContentOperationRules.RefuseTypeViewAsync(caller.User, _permissions, handler.ContentType, ct);
            if (refused != null)
                return refused;
            var form = await handler.GetUpsertViewModelAsync(id, QueryCollection.Empty, ct);
            if (form == null)
                return ContentOperationRules.ItemNotFound(contentType, id);
            return await FormAsync(handler, handler.IsContentType ? _fields : null, id, form, ct);
        });

    public async Task<int?> GetVersionNumberAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => (await InVariantAsync<object>(caller, async _ =>
            _registry.GetHandler(contentType) is { } handler
                ? new ContentOperationResult<object> { VersionNumber = VersionNumberOf(await handler.GetUpsertViewModelAsync(id, QueryCollection.Empty, ct)) }
                : UnknownType(contentType))).VersionNumber;

    public Task<ContentOperationResult<AdminSaveResult>> CreateAsync(
        ContentOperationCaller caller, string contentType, JsonElement fields, ContentParent? parent = null, CancellationToken ct = default)
        => InVariantAsync<AdminSaveResult>(caller, async variant =>
        {
            IAdminCrudHandler? handler;
            string? relation = null;
            if (parent != null)
            {
                (handler, relation, var error) = ResolveContainment(parent, contentType);
                if (error != null)
                    return error;
            }
            else if ((handler = _registry.GetHandler(contentType)) == null)
            {
                return UnknownType(contentType);
            }

            // The form first: where the item goes and its component are in it, and the save names them to the gate.
            var (model, invalid) = Merge(handler!.CreateEmptyUpsertViewModel(), fields);
            if (model != null && relation != null)
                RelationProperties.Write(model, RelationProperties.Read(model)
                    .Where(v => v.Name != relation)
                    .Append(new RelationValue(relation, parent!.NodeId, 0, string.Empty)));

            var target = model == null ? default : handler.CreateTargetOf(model);
            var operation = new ContentOperation(
                ContentLifecycleAction.Save, handler.ContentType, ComponentKey: target.ComponentKey, ParentNodeId: target.ParentNodeId);
            // A refusal comes before what is wrong with the fields.
            if (await ContentOperationRules.RefuseAsync(handler, operation, _lifecycle, ct) is { } refused)
                return refused;
            if (model == null)
                return invalid!;
            // A save of a form with an id changes that item, which the gate was not asked about.
            if (ItemIdOf(model) is { Id: { } named } item && named != Guid.Empty)
                return new ContentOperationError(ContentFailureKind.Invalid,
                    $"A new item gets its own id: leave '{JsonNamingPolicy.CamelCase.ConvertName(item.Field!)}' out, or update the item instead.", item.Field);
            using var written = SavedVersionScope.Begin();
            return Saved(await handler.SaveUpsertAsync(model, ct), written, null, variant);
        });

    public Task<ContentOperationResult<AdminSaveResult>> UpdateAsync(
        ContentOperationCaller caller, string contentType, Guid id, JsonElement fields, int? expectedVersionNumber = null,
        CancellationToken ct = default)
        => WriteAsync<AdminSaveResult>(caller, contentType, ContentLifecycleAction.Save, id, async (handler, variant) =>
        {
            var existing = await ContentOperationRules.GetUpsertForVariantAsync(handler, id, _variantScope, QueryCollection.Empty, ct);
            if (existing == null)
                return ContentOperationRules.ItemNotFound(contentType, id);
            if (expectedVersionNumber != null)
            {
                if (ExpectedVersionOf(existing) == null)
                    return NotSupported($"Content type '{contentType}' does not check an expected version.");
                if (VersionNumberOf(existing) != expectedVersionNumber)
                    return new ContentOperationError(ContentFailureKind.Stale, ContentStore<PageDTO>.StaleVersionMessage);
            }

            var (model, invalid) = Merge(existing, fields);
            if (model == null)
                return invalid!;
            // The save goes to the item the form names, which must stay the one that was checked.
            if (ItemIdOf(model) is var item && item.Id != ItemIdOf(existing).Id)
                return new ContentOperationError(ContentFailureKind.Invalid,
                    $"'{JsonNamingPolicy.CamelCase.ConvertName(item.Field!)}' cannot be changed: it must be the id of the item being updated.", item.Field);
            // The save checks it again, in the store, against a write that came in between.
            if (expectedVersionNumber != null)
                ExpectedVersionOf(model)!.SetValue(model, expectedVersionNumber);
            return await SavedAsync(id, variant, () => handler.SaveUpsertAsync(model, ct));
        }, ct);

    public Task<ContentOperationResult<ContentDeletion>> DeleteAsync(
        ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => InVariantAsync<ContentDeletion>(caller, async variant =>
        {
            if (_registry.GetHandler(contentType) is not { } handler)
                return UnknownType(contentType);
            // A culture selects one translation: delete only it, never the whole item (and its child pages). A zone item is
            // removed in the variant (an inactive version), never deleted with its variant.
            var translation = variant != ContentVariant.Default && !handler.DeleteRemovesItem;
            var action = translation ? ContentLifecycleAction.DeleteVariant : ContentLifecycleAction.Delete;
            if (await ContentOperationRules.RefuseAsync(handler, new ContentOperation(action, handler.ContentType, id), _lifecycle, ct) is { } refused)
                return refused;

            if (translation)
            {
                var deleted = await handler.DeleteVariantAsync(id, variant.Culture, variant.Segment, ct);
                return deleted.Success
                    ? new ContentDeletion(true)
                    : new ContentOperationError(deleted.FailureKind!.Value, deleted.ErrorMessage ?? "The variant could not be deleted.");
            }

            var result = await handler.TryDeleteAsync(id, ct);
            if (result.Success)
                return new ContentDeletion(true, result.DeletedDescendants);
            var error = new ContentOperationError(
                await KindAsync(result.ErrorMessage, id, ct), result.ErrorMessage ?? "The item could not be deleted.");
            return new ContentOperationResult<ContentDeletion>
            {
                Error = error,
                Value = result.ErrorMessage == null ? new ContentDeletion(false, result.DeletedDescendants) : null,
            };
        });

    public Task<ContentOperationResult<AdminSaveResult>> PublishAsync(
        ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => WriteAsync<AdminSaveResult>(caller, contentType, ContentLifecycleAction.Publish, id, async (handler, variant) =>
            handler.SupportsPublishing
                ? await SavedAsync(id, variant, () => handler.PublishAsync(id, ct))
                : NotSupported($"Content type '{contentType}' does not support publishing."), ct);

    public Task<ContentOperationResult<AdminSaveResult>> UnpublishAsync(
        ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => WriteAsync<AdminSaveResult>(caller, contentType, ContentLifecycleAction.Unpublish, id, async (handler, variant) =>
            handler.SupportsPublishing
                ? await SavedAsync(id, variant, () => handler.UnpublishAsync(id, ct))
                : NotSupported($"Content type '{contentType}' does not support publishing."), ct);

    public async Task<ContentOperationResult<AdminSaveResult>> ReviewAsync(
        ContentOperationCaller caller, string contentType, Guid id, string? action, string? reason, CancellationToken ct = default)
    {
        ContentLifecycleAction? review = action?.Trim().ToLowerInvariant() switch
        {
            "submit" => ContentLifecycleAction.Submit,
            "approve" => ContentLifecycleAction.Approve,
            "reject" => ContentLifecycleAction.Reject,
            _ => null,
        };
        if (review == null)
            return new ContentOperationError(ContentFailureKind.Invalid, $"Unknown review action '{action}': use submit, approve or reject.");
        return await WriteAsync<AdminSaveResult>(caller, contentType, review.Value, id, async (handler, variant) =>
            handler.SupportsPublishing
                ? await SavedAsync(id, variant, () => handler.ReviewAsync(id, review.Value, reason, ct))
                : NotSupported($"Content type '{contentType}' does not support review."), ct);
    }

    public Task<ContentOperationResult<ContentItemState>> GetStateAsync(
        ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => ReadAsync<ContentItemState>(caller, async selected =>
        {
            if (_registry.GetHandler(contentType) is not { } handler)
                return UnknownType(contentType);
            if (await ContentOperationRules.RefuseViewAsync(caller.User, _items, contentType, id, ct) is { } refused)
                return refused;
            var variants = await handler.GetVariantsAsync(id, ct);

            // The state is the selected variant's, not the newest version of any variant. A handler that does not report
            // variants still reports state from the scoped history.
            if (variants.Count > 0)
            {
                var current = variants.FirstOrDefault(v => v.Culture == selected.Culture && v.Segment == selected.Segment);
                return new ContentItemState(
                    current?.IsPublished ?? false, current?.HasDraft ?? false, current?.CurrentVersionNumber, variants);
            }

            var history = await handler.GetVersionHistoryViewModelAsync(id, ct);
            if (history == null)
                return ContentOperationRules.ItemNotFound(contentType, id);
            return new ContentItemState(
                history.Versions.Any(v => v.IsPublished),
                history.Versions.Any(v => ContentVersionStates.IsPending(v.State) && v.IsLatest),
                history.Versions.FirstOrDefault(v => v.IsLatest)?.Version,
                variants);
        });

    public Task<ContentOperationResult<AdminSaveResult>> CreateVariantAsync(
        ContentOperationCaller caller, string contentType, Guid id, Guid? sourceVersionId = null, CancellationToken ct = default)
        => OnVariantAsync(caller, contentType, ContentLifecycleAction.CreateVariant, id,
            (handler, variant) => handler.CreateVariantAsync(id, variant.Culture, variant.Segment, sourceVersionId, ct), ct);

    public Task<ContentOperationResult<AdminSaveResult>> DeleteVariantAsync(
        ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default)
        => OnVariantAsync(caller, contentType, ContentLifecycleAction.DeleteVariant, id,
            (handler, variant) => handler.DeleteVariantAsync(id, variant.Culture, variant.Segment, ct), ct);

    /// <summary>
    /// A write on a variant as a whole: it runs in the default variant and names the caller's, to the gate too (as the
    /// store's own write does).
    /// </summary>
    private async Task<ContentOperationResult<AdminSaveResult>> OnVariantAsync(
        ContentOperationCaller caller, string contentType, ContentLifecycleAction action, Guid id,
        Func<IAdminCrudHandler, ContentVariant, Task<AdminSaveResult>> write, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var (variant, invalid) = ContentOperationRules.ToVariant(caller.Culture, caller.Segment, _site, _axes, _variantScope);
        if (invalid != null)
            return invalid;
        using var scope = _variantScope?.Use(ContentVariant.Default);
        if (_registry.GetHandler(contentType) is not { } handler)
            return UnknownType(contentType);
        var operation = new ContentOperation(action, handler.ContentType, id, Variant: variant);
        if (await ContentOperationRules.RefuseAsync(handler, operation, _lifecycle, ct) is { } refused)
            return refused;
        return await SavedAsync(id, variant, () => write(handler, variant));
    }

    // ─── shared ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Runs <paramref name="work"/> in the variant the caller names. The scope is opened for the default variant as well: the
    /// request may already have another one selected.
    /// </summary>
    private async Task<ContentOperationResult<T>> InVariantAsync<T>(
        ContentOperationCaller caller, Func<ContentVariant, Task<ContentOperationResult<T>>> work)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var (variant, error) = ContentOperationRules.ToVariant(caller.Culture, caller.Segment, _site, _axes, _variantScope);
        if (error != null)
            return error;
        using var scope = _variantScope?.Use(variant);
        return await work(variant);
    }

    /// <summary><see cref="InVariantAsync{T}"/> for a read: its lists and counts hold only what the caller may view.</summary>
    private Task<ContentOperationResult<T>> ReadAsync<T>(
        ContentOperationCaller caller, Func<ContentVariant, Task<ContentOperationResult<T>>> work)
        => InVariantAsync<T>(caller, async variant =>
        {
            using var filter = _filters?.Use();
            return await work(variant);
        });

    /// <summary>A write as <paramref name="action"/> on <paramref name="id"/> in the caller's variant, once the gate allows it.</summary>
    private Task<ContentOperationResult<T>> WriteAsync<T>(
        ContentOperationCaller caller, string contentType, ContentLifecycleAction action, Guid? id,
        Func<IAdminCrudHandler, ContentVariant, Task<ContentOperationResult<T>>> work, CancellationToken ct)
        => InVariantAsync<T>(caller, async variant =>
        {
            if (_registry.GetHandler(contentType) is not { } handler)
                return UnknownType(contentType);
            if (await ContentOperationRules.RefuseAsync(handler, new ContentOperation(action, handler.ContentType, id), _lifecycle, ct) is { } refused)
                return refused;
            return await work(handler, variant);
        });

    /// <summary>A form the caller may read, without the fields they may not view.</summary>
    private static async Task<ContentOperationResult<object>> FormAsync(
        IAdminCrudHandler handler, IContentFieldAccess? fields, Guid? nodeId, object form, CancellationToken ct)
    {
        // Before the fields are emptied: the version number may be one of them.
        var version = VersionNumberOf(form);
        var hidden = await ContentOperationRules.HideFieldsAsync(fields, handler.ContentType, nodeId, form, ct);
        return new ContentOperationResult<object>
        {
            Value = form,
            VersionNumber = version,
            HiddenFields = hidden.Select(JsonNamingPolicy.CamelCase.ConvertName).ToList(),
        };
    }

    /// <summary>Runs a write of <paramref name="id"/> and answers with the version number that write left the variant at.</summary>
    private static async Task<ContentOperationResult<AdminSaveResult>> SavedAsync(Guid id, ContentVariant variant, Func<Task<AdminSaveResult>> write)
    {
        using var written = SavedVersionScope.Begin();
        return Saved(await write(), written, id, variant);
    }

    /// <summary>
    /// The write handler's answer; one it refused is both the answer and the error. <paramref name="id"/> is the item written,
    /// none for a new one, which the answer names.
    /// </summary>
    private static ContentOperationResult<AdminSaveResult> Saved(
        AdminSaveResult result, SavedVersionScope written, Guid? id, ContentVariant variant) => new()
    {
        Value = result,
        VersionNumber = result is { Success: true } && (id ?? result.NodeId) is { } saved ? written.NumberOf(saved, variant) : null,
        Error = result is { Success: false }
            ? new ContentOperationError(result.FailureKind!.Value, result.ErrorMessage ?? "The change was not made.", result.ErrorField)
            : null,
    };

    /// <summary><paramref name="fields"/> over <paramref name="form"/>; an unknown field or a value of the wrong type is an error.</summary>
    private static (object? Model, ContentOperationError? Error) Merge(object form, JsonElement fields)
    {
        try
        {
            var (model, error) = ContentFieldMerger.TryMerge(form, fields);
            return (model, model == null ? new ContentOperationError(ContentFailureKind.Invalid, error!) : null);
        }
        catch (JsonException ex)
        {
            return (null, new ContentOperationError(ContentFailureKind.Invalid, $"The value of '{ex.Path}' could not be read.") { Cause = ex });
        }
    }

    /// <summary>The kind of a failure known only by its message: an unlisted one on an item that does not exist is "not found".</summary>
    private async Task<ContentFailureKind> KindAsync(string? message, Guid id, CancellationToken ct)
        => ContentFailures.Find(message)
           ?? (_items != null && await _items.RequestForAsync(ContentPermissions.View, id, ct: ct) == null
               ? ContentFailureKind.NotFound
               : ContentFailureKind.Refused);

    /// <summary>The form's expected version property, which its save checks; null for a type without one.</summary>
    private static System.Reflection.PropertyInfo? ExpectedVersionOf(object form)
        => form.GetType().GetProperty(nameof(Models.BaseContentViewModel.ExpectedVersionNumber));

    /// <summary>The item a form's save writes to, and the property that names it: <c>NodeId</c>, or <c>Id</c> on a form without one.</summary>
    private static (string? Field, Guid? Id) ItemIdOf(object form)
    {
        var property = form.GetType().GetProperty(nameof(Models.BaseContentViewModel.NodeId)) ?? form.GetType().GetProperty("Id");
        return (property?.Name, property?.GetValue(form) as Guid?);
    }

    private static int? VersionNumberOf(object? form) => form == null ? null : (int?)ExpectedVersionOf(form)?.GetValue(form);

    private static ContentOperationResult<object> Ok(object value) => new() { Value = value };

    private static ContentOperationError UnknownType(string contentType)
        => new(ContentFailureKind.NotFound, $"No content type '{contentType}' is registered.");

    private static ContentOperationError NotSupported(string message) => new(ContentFailureKind.NotSupported, message);
}
