using System.ComponentModel;
using System.Text.Json;

using ModelContextProtocol.Server;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.Mcp;

/// <summary>
/// MCP tools for content items of every registered type, answered by <see cref="IContentOperations"/>.
/// </summary>
[McpServerToolType]
public sealed class ContentToolset
{
    private readonly IContentOperations _content;
    private readonly IMcpCaller _caller;

    public ContentToolset(IContentOperations content, IMcpCaller caller)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
    }

    private ContentOperationCaller Caller(string? culture = null, string? segment = null) => new(_caller.User, culture, segment);

    [McpServerTool(Name = "list_content_types", ReadOnly = true, OpenWorld = false)]
    [Description("Lists every content type the CMS knows (e.g. contentblocks, pages, articles, contentzones) plus the admin surfaces over other tables (isContentType false, e.g. cmsroutes): whether each supports versioning, publishing or a component registry, its childTypes (the content types that can be placed under it: list_children / create_child), and the names, description and category admins gave it. A content type with hasAdminHandler false is registered in code without an admin screen, so the content tools can't edit it.")]
    public IReadOnlyList<McpContentTypeInfo> ListContentTypes()
        => _content.ListTypes()
            .Select(t => new McpContentTypeInfo(
                t.ContentType, t.DisplayName, t.SupportsVersionHistory, t.SupportsPublishing, t.ChildTypes, t.HasRegistry, t.SecondaryApiListKeys)
            {
                PluralDisplayName = t.PluralDisplayName,
                Description = t.Description,
                Category = t.Category,
                HasAdminHandler = t.HasAdminHandler,
                IsContentType = t.IsContentType,
            })
            .ToList();

    [McpServerTool(Name = "describe_content_type", ReadOnly = true, OpenWorld = false)]
    [Description("Describes the editable fields (name, label, editor type, whether required) for a content type's create/edit form. A field that links to other content carries a relation block { kind, target, many, required }: send the target item's id (or an array of ids when many). Call this before create_content or update_content to learn which fields to send. For a content zone item, componentPropertiesJson is the widget's configuration (get_registry_properties on \"widgets\" lists its fields); a relation field there can inherit from the item's ancestors instead of naming an item: send \"{field}@inherit\": { \"type\": \"<content type>\", \"relation\": \"<relation name>\" or null } in place of the id.")]
    public async Task<McpContentTypeDescription> DescribeContentType(
        [Description("The content type, e.g. \"contentblocks\" or \"pages\".")] string contentType,
        CancellationToken ct = default)
    {
        var type = McpToolHelpers.Answer(await _content.DescribeTypeAsync(Caller(), contentType, ct));
        return new McpContentTypeDescription(type.ContentType, type.DisplayName, McpToolHelpers.ToFields(type.Fields));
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
        => McpToolHelpers.Answer(await _content.ListAsync(Caller(culture, segment), contentType, skip, take, ct));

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
        => McpToolHelpers.Answer(await _content.ListSecondaryAsync(Caller(culture, segment), contentType, key, skip, take, ct));

    [McpServerTool(Name = "get_content", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the full editable view model for a single content item by its id.")]
    public async Task<object> GetContent(
        [Description("The content type.")] string contentType,
        [Description("The item id (Guid).")] Guid id,
        [Description("Optional: the variant culture to read (e.g. \"fr-ca\"); the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.GetAsync(Caller(culture, segment), contentType, id, ct));

    [McpServerTool(Name = "create_content", Destructive = false, OpenWorld = false)]
    [Description("Creates a new content item. Supply the fields described by describe_content_type as a JSON object.")]
    public async Task<AdminSaveResult> CreateContent(
        [Description("The content type to create.")] string contentType,
        [Description("A JSON object of field values, e.g. { \"title\": \"Hello\", \"content\": \"<p>Hi</p>\" }. An unknown field name is rejected.")] JsonElement fields,
        [Description("Optional: the variant culture to create in (e.g. \"fr-ca\"); the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.CreateAsync(Caller(culture, segment), contentType, fields, ct: ct));

    [McpServerTool(Name = "update_content", OpenWorld = false)] // Destructive left at its true default: overwrites existing values
    [Description("Updates an existing content item. Only the supplied fields are changed; existing values are preserved otherwise.")]
    public async Task<AdminSaveResult> UpdateContent(
        [Description("The content type.")] string contentType,
        [Description("The id of the item to update.")] Guid id,
        [Description("A JSON object of field values to change. An unknown field name is rejected.")] JsonElement fields,
        [Description("Optional: the variant culture to edit (e.g. \"fr-ca\"). A missing variant starts from the default's current draft.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.UpdateAsync(Caller(culture, segment), contentType, id, fields, ct: ct));

    [McpServerTool(Name = "delete_content", OpenWorld = false)] // Destructive left at its true default: takes the item off the site
    [Description("Deletes a content item by id, together with the items it contains (an article list's articles; a page's whole subtree of child pages, with their zones and routes); deletedDescendants counts them, leaving out zones and widgets. Content goes to the recycle bin (list_deleted_content, restore_deleted_content), not away for good; the registries (content types, widgets, page types, form components) and CMS route rows are deleted for good. A delete is refused, with the reason, while another item still references it. With culture/segment selecting a non-default variant it deletes only that translation (the item's other languages are kept; a content zone item is instead removed in that variant); use delete_variant or omit culture to delete the whole item.")]
    public async Task<McpDeleteResult> DeleteContent(
        [Description("The content type.")] string contentType,
        [Description("The id of the item to delete.")] Guid id,
        [Description("Optional: the variant culture to act in; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        var deletion = McpToolHelpers.Answer(await _content.DeleteAsync(Caller(culture, segment), contentType, id, ct));
        return new McpDeleteResult(deletion.Deleted, deletion.DeletedDescendants);
    }

    [McpServerTool(Name = "publish_content", Idempotent = true, OpenWorld = false)] // Destructive left at its true default: swaps what the live site serves
    [Description("Publishes the current draft of a content item, making it the live published version. It acts as your token's user and needs that type's publish role.")]
    public async Task<AdminSaveResult> PublishContent(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item to publish.")] Guid nodeId,
        [Description("Optional: the variant culture to publish (e.g. \"fr-ca\"); the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.PublishAsync(Caller(culture, segment), contentType, nodeId, ct));

    [McpServerTool(Name = "unpublish_content", OpenWorld = false)] // Destructive left at its true default: removes content from the live site
    [Description("Unpublishes the current published version of a content item. If a separate draft exists it is left untouched and the published version is archived.")]
    public async Task<AdminSaveResult> UnpublishContent(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item to unpublish.")] Guid nodeId,
        [Description("Optional: the variant culture to unpublish; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.UnpublishAsync(Caller(culture, segment), contentType, nodeId, ct));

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
        => McpToolHelpers.Answer(await _content.ReviewAsync(Caller(culture, segment), contentType, nodeId, action, reason, ct));

    [McpServerTool(Name = "get_content_state", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the current draft/published state of a content item as { isPublished, hasDraft, currentVersionNumber, variants }. The state is for the selected variant (culture/segment when given, else the default), and variants lists every variant the item has: { culture, segment, isDefault, isPublished, hasDraft, currentVersionNumber }.")]
    public async Task<object> GetContentState(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item.")] Guid nodeId,
        [Description("Optional: the variant culture whose state to report; the site's default culture when omitted.")] string? culture = null,
        [Description("Optional: the variant segment; the default segment when omitted.")] string? segment = null,
        CancellationToken ct = default)
    {
        var state = McpToolHelpers.Answer(await _content.GetStateAsync(Caller(culture, segment), contentType, nodeId, ct));
        return new
        {
            isPublished = state.IsPublished,
            hasDraft = state.HasDraft,
            currentVersionNumber = state.CurrentVersionNumber,
            variants = state.Variants,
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
        => McpToolHelpers.Answer(await _content.CreateVariantAsync(Caller(culture, segment), contentType, nodeId, sourceVersionId, ct));

    [McpServerTool(Name = "delete_variant", OpenWorld = false)] // Destructive left at its true default: deletes a variant's versions
    [Description("Deletes one variant (translation) of a content item: its versions go to the recycle bin, where restore_deleted_content can bring them back. The default variant is kept, and a live variant must be unpublished first; deleting the item itself still deletes every variant.")]
    public async Task<AdminSaveResult> DeleteVariant(
        [Description("The content type.")] string contentType,
        [Description("The node id of the item.")] Guid nodeId,
        [Description("The variant culture to delete (a BCP 47 tag, e.g. \"fr-ca\").")] string culture,
        [Description("Optional: the variant segment (a module's opaque key).")] string? segment = null,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.DeleteVariantAsync(Caller(culture, segment), contentType, nodeId, ct));

    [McpServerTool(Name = "list_registry", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the registry entries for a content type that has one (e.g. available page controllers for \"pages\", or view components for \"contentzones\").")]
    public async Task<object> ListRegistry(
        [Description("The content type whose registry to list.")] string contentType,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.ListRegistryAsync(Caller(), contentType, ct));

    [McpServerTool(Name = "get_registry_properties", ReadOnly = true, OpenWorld = false)]
    [Description("Gets the configurable properties for a single registry entry (e.g. a page controller's configuration fields). A widget field marked inheritable (a content relation) can take its value from the item's ancestors: in the item's componentPropertiesJson send \"{name}@inherit\": { \"type\": \"faqs\", \"relation\": \"FaqTopicId\" } (the nearest ancestor rendering that type, then its relation; relation null = the item itself) instead of an id; a binding with no providing ancestor renders empty.")]
    public async Task<object> GetRegistryProperties(
        [Description("The content type whose registry to query.")] string contentType,
        [Description("The registry entry name.")] string name,
        CancellationToken ct = default)
        => McpToolHelpers.Answer(await _content.GetRegistryEntryAsync(Caller(), contentType, name, ct));
}