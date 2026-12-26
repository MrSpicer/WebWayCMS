using System.ComponentModel;
using System.Text.Json;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for top-level content types, delegating to the same
/// <see cref="IAdminHandlerRegistry"/> the admin UI uses. Covers every registered content type.
/// </summary>
[McpServerToolType]
public sealed class ContentToolset
{
    private readonly IAdminHandlerRegistry _registry;
    private readonly IEnumerable<IAdminCrudHandler> _handlers;
    private readonly IMcpCaller _caller;
    private readonly IContentLifecycle? _lifecycle;
    private readonly ContentRelationRegistry? _relations;
    private readonly IContentTypeRegistry? _contentTypes;
    private readonly IContentTypeRegistrationService? _registrations;
    private readonly IContentVariantScope? _variantScope;
    private readonly ISiteContext? _siteContext;
    private readonly IEnumerable<IContentVariantAxis>? _variantAxes;
    private readonly IItemPermissions? _items;
    private readonly IContentFieldAccess? _fields;
    private readonly IPermissionService? _permissions;

    /// <param name="items">Refuses reads of items the caller may not view; none (unit tests) refuses none.</param>
    /// <param name="fields">Empties the fields the caller may not view; none (unit tests) empties none.</param>
    /// <param name="permissions">Refuses reads of a type that is not content the caller may not view; none (unit tests) refuses none.</param>
    public ContentToolset(
        IAdminHandlerRegistry registry,
        IEnumerable<IAdminCrudHandler> handlers,
        IMcpCaller caller,
        ContentRelationRegistry? relations = null,
        IContentTypeRegistry? contentTypes = null,
        IContentTypeRegistrationService? registrations = null,
        IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null,
        ISiteContext? siteContext = null,
        IEnumerable<IContentVariantAxis>? variantAxes = null,
        IItemPermissions? items = null,
        IContentFieldAccess? fields = null,
        IPermissionService? permissions = null)
    {
        _permissions = permissions;
        _items = items;
        _fields = fields;
        _lifecycle = lifecycle;
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _relations = relations;
        _contentTypes = contentTypes;
        _registrations = registrations;
        _variantScope = variantScope;
        _siteContext = siteContext;
        _variantAxes = variantAxes;
    }

    [McpServerTool(Name = "list_content_types", ReadOnly = true, OpenWorld = false)]
    [Description("Lists every content type the CMS knows (e.g. contentblocks, pages, articles, contentzones) plus the admin surfaces over other tables (isContentType false, e.g. cmsroutes): whether each supports versioning, publishing or a component registry, its childTypes (the content types that can be placed under it: list_children / create_child), and the names, description and category admins gave it. A content type with hasAdminHandler false is registered in code without an admin screen, so the content tools can't edit it.")]
    public IReadOnlyList<McpContentTypeInfo> ListContentTypes()
    {
        var names = _registrations?.GetPublishedByKey() ?? new Dictionary<string, ContentTypeRegistrationDTO>();
        var listed = new List<McpContentTypeInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var handler in _handlers)
        {
            seen.Add(handler.ContentType);
            listed.Add(WithRegistration(
                new McpContentTypeInfo(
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
                new McpContentTypeInfo(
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

    private static McpContentTypeInfo WithRegistration(
        McpContentTypeInfo info, IReadOnlyDictionary<string, ContentTypeRegistrationDTO> names)
        => names.TryGetValue(info.ContentType, out var registration)
            ? info with
            {
                PluralDisplayName = registration.PluralDisplayName,
                Description = registration.Description,
                Category = registration.Category,
            }
            : info;

    [McpServerTool(Name = "describe_content_type", ReadOnly = true, OpenWorld = false)]
    [Description("Describes the editable fields (name, label, editor type, whether required) for a content type's create/edit form. A field that links to other content carries a relation block { kind, target, many, required }: send the target item's id (or an array of ids when many). Call this before create_content or update_content to learn which fields to send. For a content zone item, componentPropertiesJson is the widget's configuration (get_registry_properties on \"widgets\" lists its fields); a relation field there can inherit from the item's ancestors instead of naming an item: send \"{field}@inherit\": { \"type\": \"<content type>\", \"relation\": \"<relation name>\" or null } in place of the id.")]
    public async Task<McpContentTypeDescription> DescribeContentType(
        [Description("The content type, e.g. \"contentblocks\" or \"pages\".")] string contentType,
        CancellationToken ct = default)
    {
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireTypeFormAsync(_caller, _permissions, handler.ContentType, ct);
        var vm = handler.CreateEmptyUpsertViewModel();
        return new McpContentTypeDescription(
            handler.ContentType,
            handler.DisplayName,
            McpToolHelpers.DescribeFields(vm));
    }

    [McpServerTool(Name = "list_content", ReadOnly = true, OpenWorld = false)]
    [Description("Lists existing items of a content type, one page at a time: { items: [{ id, title }], total, skip, take }, newest first. Page with skip until skip + items.length reaches total. Articles and the article lists they belong to are separate types: list \"articles\" for articles and \"articlelists\" for lists.")]
    public async Task<ContentPage<object>> ListContent(
        [Description("The content type to list.")] string contentType,
        [Description("How many items to skip (default 0).")] int skip = 0,
        [Description("Page size (default 50, max 200).")] int take = ContentPaging.DefaultTake,
        [Description("Optional: the variant culture to list (e.g. \"fr-ca\"); the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment (a module's opaque key); the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        if (!handler.IsContentType)
            await McpToolHelpers.RequireTypeViewAsync(_caller, _permissions, handler.ContentType, ct);
        return await handler.GetApiListPageAsync(skip, take, ct);
    }

    [McpServerTool(Name = "list_secondary_content", ReadOnly = true, OpenWorld = false)]
    [Description("Lists a content type's additional named list, one page at a time: { items: [{ id, title }], total, skip, take }. Use list_content_types to discover which keys a content type exposes (secondaryApiListKeys).")]
    public async Task<ContentPage<object>> ListSecondaryContent(
        [Description("The content type that owns the secondary list.")] string contentType,
        [Description("The secondary list key, e.g. \"articlelists\".")] string key,
        [Description("How many items to skip (default 0).")] int skip = 0,
        [Description("Page size (default 50, max 200).")] int take = ContentPaging.DefaultTake,
        [Description("Optional: the variant culture to list; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        if (!handler.SecondaryApiListKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            var message = handler.SecondaryApiListKeys.Count == 0
                ? $"Content type '{contentType}' exposes no secondary lists."
                : $"Content type '{contentType}' has no secondary list '{key}'. Valid keys: {string.Join(", ", handler.SecondaryApiListKeys)}.";
            throw new McpException(message);
        }
        return ContentPage<object>.From(await handler.GetSecondaryApiListAsync(key, ct), skip, take);
    }

    [McpServerTool(Name = "get_content", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the full editable view model for a single content item by its id.")]
    public async Task<object> GetContent(
        [Description("The content type.")] string contentType,
        [Description("The item id (Guid).")] Guid id,
        [Description("Optional: the variant culture to read (e.g. \"fr-ca\"); the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        if (handler.IsContentType)
            await McpToolHelpers.RequireViewAsync(_caller, _items, contentType, id, ct);
        else
            await McpToolHelpers.RequireTypeViewAsync(_caller, _permissions, handler.ContentType, ct);
        var vm = await handler.GetUpsertViewModelAsync(id, McpToolHelpers.EmptyQuery, ct);
        if (vm == null)
            throw new McpException($"No '{contentType}' item found with id '{id}'.");
        return handler.IsContentType ? await McpToolHelpers.HideFieldsAsync(_fields, handler.ContentType, id, vm, ct) : vm;
    }

    [McpServerTool(Name = "create_content", Destructive = false, OpenWorld = false)]
    [Description("Creates a new content item. Supply the fields described by describe_content_type as a JSON object.")]
    public async Task<AdminSaveResult> CreateContent(
        [Description("The content type to create.")] string contentType,
        [Description("A JSON object of field values, e.g. { \"title\": \"Hello\", \"content\": \"<p>Hi</p>\" }. An unknown field name is rejected.")] JsonElement fields,
        [Description("Optional: the variant culture to create in (e.g. \"fr-ca\"); the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.Save, null, _caller, _lifecycle, ct);
        var model = McpToolHelpers.Merge(handler.CreateEmptyUpsertViewModel(), fields);
        return await handler.SaveUpsertAsync(model, ct);
    }

    [McpServerTool(Name = "update_content", OpenWorld = false)] // Destructive left at its true default: overwrites existing values
    [Description("Updates an existing content item. Only the supplied fields are changed; existing values are preserved otherwise.")]
    public async Task<AdminSaveResult> UpdateContent(
        [Description("The content type.")] string contentType,
        [Description("The id of the item to update.")] Guid id,
        [Description("A JSON object of field values to change. An unknown field name is rejected.")] JsonElement fields,
        [Description("Optional: the variant culture to edit (e.g. \"fr-ca\"). A missing variant starts from the default's current draft.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.Save, id, _caller, _lifecycle, ct);
        var existing = await McpToolHelpers.GetUpsertForVariantAsync(
            handler, id, _variantScope, McpToolHelpers.EmptyQuery, ct);
        if (existing == null)
            throw new McpException($"No '{contentType}' item found with id '{id}'.");
        var model = McpToolHelpers.Merge(existing, fields);
        return await handler.SaveUpsertAsync(model, ct);
    }

    [McpServerTool(Name = "delete_content", OpenWorld = false)] // Destructive left at its true default: takes the item off the site
    [Description("Deletes a content item by id, together with the items it contains (an article list's articles; a page's whole subtree of child pages, with their zones and routes); deletedDescendants counts them, leaving out zones and widgets. Content goes to the recycle bin (list_deleted_content, restore_deleted_content), not away for good; the registries (content types, widgets, page types, form components) and CMS route rows are deleted for good. A delete is refused, with the reason, while another item still references it. With culture/segment selecting a non-default variant it deletes only that translation (the item's other languages are kept; a content zone item is instead removed in that variant); use delete_variant or omit culture to delete the whole item.")]
    public async Task<McpDeleteResult> DeleteContent(
        [Description("The content type.")] string contentType,
        [Description("The id of the item to delete.")] Guid id,
        [Description("Optional: the variant culture to act in; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        var variant = McpToolHelpers.ToVariant(culture, segment, _siteContext, _variantAxes, _variantScope);
        // A zone item is removed in the variant (an inactive version), never deleted with its variant.
        if (variant != ContentVariant.Default && !handler.DeleteRemovesItem)
        {
            // A culture selects one translation: delete only it, never the whole item (and its child pages).
            await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.DeleteVariant, id, _caller, _lifecycle, ct);
            return await McpToolHelpers.DeleteVariantAsync(handler, id, variant, ct);
        }
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.Delete, id, _caller, _lifecycle, ct);
        var result = await handler.TryDeleteAsync(id, ct);
        if (!result.Success && result.ErrorMessage != null)
            throw new McpException(result.ErrorMessage);
        return new McpDeleteResult(result.Success, result.DeletedDescendants);
    }

    [McpServerTool(Name = "publish_content", Idempotent = true, OpenWorld = false)] // Destructive left at its true default: swaps what the live site serves
    [Description("Publishes the current draft of a content item, making it the live published version. It acts as your token's user and needs that type's publish role.")]
    public async Task<AdminSaveResult> PublishContent(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item to publish.")] Guid nodeId,
        [Description("Optional: the variant culture to publish (e.g. \"fr-ca\"); the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.Publish, nodeId, _caller, _lifecycle, ct);
        if (!handler.SupportsPublishing)
            throw new McpException($"Content type '{contentType}' does not support publishing.");
        return await handler.PublishAsync(nodeId, ct);
    }

    [McpServerTool(Name = "unpublish_content", OpenWorld = false)] // Destructive left at its true default: removes content from the live site
    [Description("Unpublishes the current published version of a content item. If a separate draft exists it is left untouched and the published version is archived.")]
    public async Task<AdminSaveResult> UnpublishContent(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item to unpublish.")] Guid nodeId,
        [Description("Optional: the variant culture to unpublish; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.Unpublish, nodeId, _caller, _lifecycle, ct);
        if (!handler.SupportsPublishing)
            throw new McpException($"Content type '{contentType}' does not support publishing.");
        return await handler.UnpublishAsync(nodeId, ct);
    }

    [McpServerTool(Name = "review_content", Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description("Moves a content item's current draft through review: \"submit\" sends a draft for approval, \"approve\" approves a draft (in review or not), \"reject\" sends a draft in review or approved back to draft, with an optional reason kept in its change note. A type the site lists in the Review:ApprovalTypes setting is published only from an approved draft. It acts as your token's user and needs that action's permission (approving your own change also needs content.approve-own).")]
    public async Task<AdminSaveResult> ReviewContent(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item.")] Guid nodeId,
        [Description("\"submit\", \"approve\" or \"reject\".")] string action,
        [Description("Optional: why a draft is rejected; kept in its change note.")] string? reason = null,
        [Description("Optional: the variant culture; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        var review = action?.Trim().ToLowerInvariant() switch
        {
            "submit" => ContentLifecycleAction.Submit,
            "approve" => ContentLifecycleAction.Approve,
            "reject" => ContentLifecycleAction.Reject,
            _ => throw new McpException($"Unknown review action '{action}': use submit, approve or reject."),
        };
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireAsync(handler, review, nodeId, _caller, _lifecycle, ct);
        if (!handler.SupportsPublishing)
            throw new McpException($"Content type '{contentType}' does not support review.");
        return await handler.ReviewAsync(nodeId, review, reason, ct);
    }

    [McpServerTool(Name = "get_content_state", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the current draft/published state of a content item as { isPublished, hasDraft, currentVersionNumber, variants }. The state is for the selected variant (culture/segment when given, else the default), and variants lists every variant the item has: { culture, segment, isDefault, isPublished, hasDraft, currentVersionNumber }.")]
    public async Task<object> GetContentState(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item.")] Guid nodeId,
        [Description("Optional: the variant culture whose state to report; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        var selected = McpToolHelpers.ToVariant(culture, segment, _siteContext, _variantAxes, _variantScope);
        using var _ = McpToolHelpers.UseVariant(_variantScope, culture, segment, _siteContext, _variantAxes);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireViewAsync(_caller, _items, contentType, nodeId, ct);
        var variants = await handler.GetVariantsAsync(nodeId, ct);

        // The state is the selected variant's, not the newest version of any variant. A handler that does not report
        // variants (e.g. zone items) still reports state from the scoped history.
        if (variants.Count > 0)
        {
            var current = variants.FirstOrDefault(v => v.Culture == selected.Culture && v.Segment == selected.Segment);
            return new
            {
                isPublished = current?.IsPublished ?? false,
                hasDraft = current?.HasDraft ?? false,
                currentVersionNumber = current?.CurrentVersionNumber,
                variants,
            };
        }

        var vm = await handler.GetVersionHistoryViewModelAsync(nodeId, ct);
        if (vm == null)
            throw new McpException($"No '{contentType}' item found with id '{nodeId}'.");
        return new
        {
            isPublished = vm.Versions.Any(v => v.IsPublished),
            hasDraft = vm.Versions.Any(v => WebWayCMS.Data.Models.ContentVersionStates.IsPending(v.State) && v.IsLatest),
            currentVersionNumber = vm.Versions.FirstOrDefault(v => v.IsLatest)?.Version,
            variants,
        };
    }

    [McpServerTool(Name = "create_variant", Destructive = false, OpenWorld = false)]
    [Description("Starts a new variant (culture, plus segment for a paid module) of a content item: copies a version of the default variant — by default its current draft — into a draft in that variant, which you then edit and publish. A variant that already exists is returned unchanged.")]
    public async Task<AdminSaveResult> CreateVariant(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item.")] Guid nodeId,
        [Description("The variant culture (a BCP 47 tag, e.g. \"fr-ca\").")] string culture,
        [Description("Optional: the variant segment (a module's opaque key).")] string? segment = null,
        [Description("Optional: the id of the default-variant version to copy; the default variant's current draft when omitted.")] Guid? sourceVersionId = null,
        CancellationToken ct = default)
    {
        var variant = McpToolHelpers.ToVariant(culture, segment, _siteContext, _variantAxes, _variantScope);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.CreateVariant, nodeId, _caller, _lifecycle, ct);
        return await handler.CreateVariantAsync(nodeId, variant.Culture, variant.Segment, sourceVersionId, ct);
    }

    [McpServerTool(Name = "delete_variant", OpenWorld = false)] // Destructive left at its true default: deletes a variant's versions
    [Description("Deletes one variant (translation) of a content item: its versions go to the recycle bin, where restore_deleted_content can bring them back. The default variant is kept, and a live variant must be unpublished first; deleting the item itself still deletes every variant.")]
    public async Task<AdminSaveResult> DeleteVariant(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item.")] Guid nodeId,
        [Description("The variant culture to delete (a BCP 47 tag, e.g. \"fr-ca\").")] string culture,
        [Description("Optional: the variant segment (a module's opaque key).")] string? segment = null,
        CancellationToken ct = default)
    {
        var variant = McpToolHelpers.ToVariant(culture, segment, _siteContext, _variantAxes, _variantScope);
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        await McpToolHelpers.RequireAsync(handler, ContentLifecycleAction.DeleteVariant, nodeId, _caller, _lifecycle, ct);
        return await handler.DeleteVariantAsync(nodeId, variant.Culture, variant.Segment, ct);
    }

    [McpServerTool(Name = "list_registry", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the registry entries for a content type that has one (e.g. available page controllers for \"pages\", or view components for \"contentzones\").")]
    public async Task<object> ListRegistry(
        [Description("The content type whose registry to list.")] string contentType,
        CancellationToken ct = default)
    {
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        if (handler.RegistryHandler == null)
            throw new McpException($"Content type '{contentType}' has no registry.");
        var type = await RequireRegistryAsync(handler, handler.RegistryHandler, ct);
        var entries = McpToolHelpers.Unwrap(await handler.RegistryHandler.GetAllAsync(ct))!;
        if (type == null || entries is not IEnumerable<object> all)
            return entries;
        var named = all.Select(entry => (Entry: entry, Name: NameOf(entry))).ToList();
        var known = await _fields!.KnownComponentsAsync(type, named.Select(e => e.Name).ToList(), ct);
        return named.Where(e => known.Contains(e.Name)).Select(e => e.Entry).ToList();
    }

    /// <summary>
    /// The content type whose items use the registry's entries as their component, when the caller's rights are asked per
    /// entry; else null, once the caller may view the registry's own type.
    /// </summary>
    private async Task<string?> RequireRegistryAsync(IAdminCrudHandler handler, IAdminRegistryHandler registry, CancellationToken ct)
    {
        if (registry.ItemContentType is { Length: > 0 } type)
            return _fields == null ? null : type;
        await McpToolHelpers.RequireTypeViewAsync(_caller, _permissions, handler.ContentType, ct);
        return null;
    }

    /// <summary>A listed entry's name (every registry lists its entries as <c>{ name, … }</c>).</summary>
    private static string NameOf(object entry) => (string)entry.GetType().GetProperty("name")!.GetValue(entry)!;

    [McpServerTool(Name = "get_registry_properties", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the configurable properties for a single registry entry (e.g. a page controller's configuration fields). A widget field marked inheritable (a content relation) can take its value from the item's ancestors: in the item's componentPropertiesJson send \"{name}@inherit\": { \"type\": \"faqs\", \"relation\": \"FaqTopicId\" } (the nearest ancestor rendering that type, then its relation; relation null = the item itself) instead of an id; a binding with no providing ancestor renders empty.")]
    public async Task<object> GetRegistryProperties(
        [Description("The content type whose registry to query.")] string contentType,
        [Description("The registry entry name.")] string name,
        CancellationToken ct = default)
    {
        var handler = McpToolHelpers.ResolveHandler(_registry, contentType);
        if (handler.RegistryHandler == null)
            throw new McpException($"Content type '{contentType}' has no registry.");
        var type = await RequireRegistryAsync(handler, handler.RegistryHandler, ct);
        if (type != null && !(await _fields!.KnownComponentsAsync(type, [name], ct)).Contains(name))
            throw new McpException($"You do not have permission to view or use '{name}'.");
        return McpToolHelpers.Unwrap(await handler.RegistryHandler.GetPropertiesAsync(name, ct))!;
    }
}