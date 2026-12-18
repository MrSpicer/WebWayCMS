using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// Handles admin CRUD for a single top-level content type.
/// Registered as IAdminCrudHandler and resolved by IAdminHandlerRegistry via ContentType.
/// </summary>
public interface IAdminCrudHandler
{
    /// <summary>URL segment used to identify this content type, e.g. "contentblocks", "pages".</summary>
    string ContentType { get; }

    string DisplayName { get; }

    /// <summary>
    /// Whether this handler edits a content type (a key registered with a content store, so it has content nodes
    /// and a content type registration). False for admin surfaces over other tables (CMS routes, form
    /// components), which boot validation and the content type registry then leave alone.
    /// </summary>
    bool IsContentType => true;

    /// <summary>
    /// Whether this screen has no translations: registries, CMS routes and the single-zone editor. Such screens stay
    /// in the default variant and show no language UI, whatever culture or segment the admin selected.
    /// </summary>
    bool IsCultureNeutral => false;

    /// <summary>
    /// Roles allowed for write operations (Edit POST, Delete).
    /// null = Admin only. Provide ["Admin","Editor"] to also allow editors.
    /// </summary>
    string[]? WriteRoles { get; }

    /// <summary>Whether this content type can be explicitly published/unpublished.</summary>
    bool SupportsPublishing => true;

    /// <summary>
    /// Whether a delete removes the item (an inactive version in the selected variant, restorable) instead of deleting
    /// it: content zone items. A delete in a non-default variant then removes the item there through
    /// <see cref="TryDeleteAsync"/> rather than deleting that variant (deleting a variant stays the explicit
    /// <see cref="DeleteVariantAsync"/>, e.g. MCP <c>delete_variant</c>).
    /// </summary>
    bool DeleteRemovesItem => false;

    /// <summary>Whether this content type can be previewed (renders its current draft).</summary>
    bool SupportsPreview => false;

    /// <summary>Roles allowed to publish/unpublish. Defaults to <see cref="WriteRoles"/>.</summary>
    string[]? PublishRoles => WriteRoles;

    /// <summary>Absolute Razor view path, e.g. "~/Views/AdminContentBlock/ContentBlocks.cshtml".</summary>
    string IndexViewPath { get; }

    /// <summary>Absolute Razor view path for the create/edit form.</summary>
    string UpsertViewPath { get; }

    Task<object> GetIndexViewModelAsync(CancellationToken ct = default);

    /// <summary>
    /// Returns the index view model, allowing handlers to filter based on query parameters.
    /// Default implementation falls through to the parameterless overload.
    /// </summary>
    Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
        => GetIndexViewModelAsync(ct);

    /// <summary>
    /// Returns the upsert view model, or null if the record was not found.
    /// id is null for create. query carries extra GET params (e.g. parentRoute for pages).
    /// </summary>
    Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default);

    object CreateEmptyUpsertViewModel();

    Task<AdminSaveResult> SaveUpsertAsync(object model, CancellationToken ct = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// <see cref="DeleteAsync"/> with the reason a delete was refused (e.g. the item is still referenced)
    /// and the number of child items deleted with it, for the admin UI and MCP to show.
    /// </summary>
    async Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> TryDeleteAsync(Guid id, CancellationToken ct = default)
        => (await DeleteAsync(id, ct), null, 0);

    Task<AdminSaveResult> PublishAsync(Guid nodeId, CancellationToken ct = default)
        => Task.FromResult(new AdminSaveResult(false, "Publishing is not supported."));

    Task<AdminSaveResult> UnpublishAsync(Guid nodeId, CancellationToken ct = default)
        => Task.FromResult(new AdminSaveResult(false, "Unpublishing is not supported."));

    Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, CancellationToken ct = default)
        => Task.FromResult(new AdminSaveResult(false, "Restoring versions is not supported."));

    /// <summary>
    /// <see cref="RestoreVersionAsync(Guid, CancellationToken)"/>, refused when the item's current version is
    /// no longer <paramref name="expectedVersionNumber"/> (the admin history page and MCP
    /// <c>restore_child_version</c> pass what they last read). The default ignores the expected version.
    /// </summary>
    Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, int? expectedVersionNumber, CancellationToken ct = default)
        => RestoreVersionAsync(versionId, ct);

    /// <summary>A restore's error when the version does not exist.</summary>
    const string VersionNotFoundMessage = "Version not found.";

    /// <summary>Returns [ { id, title } ] for entity picker dropdowns.</summary>
    Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default);

    /// <summary>
    /// One page of <see cref="GetApiListAsync(CancellationToken)"/> with the total (MCP <c>list_content</c>);
    /// <paramref name="skip"/>/<paramref name="take"/> are normalized by <see cref="ContentPaging.Normalize"/>. By
    /// default the whole list is read and paged in memory; a handler over a content store pages in the database.
    /// </summary>
    async Task<ContentPage<object>> GetApiListPageAsync(int skip, int take, CancellationToken ct = default)
        => ContentPage<object>.From(await GetApiListAsync(ct), skip, take);

    /// <summary>
    /// The list for a containment picker on the form of node <paramref name="excludeSubtreeOf"/>: that
    /// node and its containment descendants can't contain it, so a handler may leave them out. By
    /// default it is the plain <see cref="GetApiListAsync(CancellationToken)"/> list (the relation binder
    /// still refuses such a pick on save).
    /// </summary>
    Task<IEnumerable<object>> GetApiListExcludingSubtreeAsync(Guid excludeSubtreeOf, CancellationToken ct = default)
        => GetApiListAsync(ct);

    /// <summary>Whether this handler exposes additional named API lists (e.g. "articlelists").</summary>
    bool HasSecondaryApiList { get; }

    /// <summary>The names of the additional API lists exposed by <see cref="GetSecondaryApiListAsync"/>.</summary>
    IReadOnlyList<string> SecondaryApiListKeys => [];

    /// <summary>Returns a secondary named list, keyed by an arbitrary string.</summary>
    Task<IEnumerable<object>> GetSecondaryApiListAsync(string key, CancellationToken ct = default);

    /// <summary>
    /// The current drafts that relation <paramref name="relationName"/> (a containment this type declares)
    /// places under <paramref name="parentNodeId"/>, by position, then newest first.
    /// </summary>
    Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenAsync(string relationName, Guid parentNodeId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<RelatedChild>>([]);

    /// <summary>
    /// <see cref="GetRelatedChildrenAsync"/> along the ambient write variant's fallback chain, for the admin children
    /// panel: a child with no version in the selected variant shows its fallback's draft, marked by the variant that
    /// draft belongs to. MCP keeps the plain <see cref="GetRelatedChildrenAsync"/> (only the requested variant's items).
    /// </summary>
    Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenInChainAsync(string relationName, Guid parentNodeId, CancellationToken ct = default)
        => GetRelatedChildrenAsync(relationName, parentNodeId, ct);

    /// <summary>
    /// Puts the children of <paramref name="parentNodeId"/> through the ordered containment
    /// <paramref name="relationName"/> in the order of <paramref name="orderedNodeIds"/> (every child, once);
    /// only the children that moved get a new version.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> ReorderRelatedAsync(
        string relationName, Guid parentNodeId, IReadOnlyList<Guid> orderedNodeIds, CancellationToken ct = default)
        => Task.FromResult<(bool Success, string? ErrorMessage)>((false, ReorderNotSupportedMessage));

    /// <summary><see cref="ReorderRelatedAsync"/>'s error for a relation that is not an ordered containment.</summary>
    const string ReorderNotSupportedMessage = "Reorder is not supported for this relation.";

    /// <summary>
    /// Moves <paramref name="childNodeId"/> under <paramref name="targetParentNodeId"/> through the containment
    /// <paramref name="relationName"/> (a new draft), at <paramref name="position"/> (0-based, clamped) when
    /// the relation is ordered. Refused when the child's current version is no longer
    /// <paramref name="expectedVersionNumber"/>.
    /// </summary>
    Task<(bool Success, string? ErrorMessage)> MoveRelatedAsync(
        string relationName, Guid childNodeId, Guid targetParentNodeId, int? position, int? expectedVersionNumber,
        CancellationToken ct = default)
        => Task.FromResult<(bool Success, string? ErrorMessage)>((false, MoveNotSupportedMessage));

    /// <summary><see cref="MoveRelatedAsync"/>'s error for a relation that is not a containment of this type.</summary>
    const string MoveNotSupportedMessage = "Move is not supported for this relation.";

    /// <summary>
    /// Starts a new variant of <paramref name="nodeId"/>: copies <paramref name="sourceVersionId"/> (by default the
    /// default variant's current draft) into a current draft in the variant. A variant that already has a current
    /// draft is returned unchanged. Segments are opaque; a module stores its segment item's node id there.
    /// </summary>
    Task<AdminSaveResult> CreateVariantAsync(
        Guid nodeId, string culture, string segment, Guid? sourceVersionId = null, CancellationToken ct = default)
        => Task.FromResult(new AdminSaveResult(false, "Creating variants is not supported for this content type."));

    /// <summary>Deletes every version of one variant (never the default, never a live one).</summary>
    Task<AdminSaveResult> DeleteVariantAsync(Guid nodeId, string culture, string segment, CancellationToken ct = default)
        => Task.FromResult(new AdminSaveResult(false, "Deleting variants is not supported for this content type."));

    /// <summary>
    /// The flash when a variant delete removed the whole item: the deleted variant was its last one, so nothing in
    /// any other language or segment remains.
    /// </summary>
    const string LastVariantDeletedMessage = "The item had no version in any other language or segment, so the item itself was deleted.";

    /// <summary>
    /// The upsert view model properties of <paramref name="viewModelType"/> the default variant owns while the current
    /// write variant (a translation, a segment) is edited: the type's <c>[Invariant]</c> members and its containments
    /// (except the zone placement). The edit form shows them read-only with a link to the default language. Empty in
    /// the default variant, for a node that has no default version, and for a type with none.
    /// </summary>
    Task<IReadOnlyCollection<string>> GetDefaultOwnedFieldsAsync(Guid nodeId, Type viewModelType, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyCollection<string>>([]);

    /// <summary>The item's variants (default first), for <c>get_content_state</c> and the admin switcher.</summary>
    Task<IReadOnlyList<ContentVariantSummary>> GetVariantsAsync(Guid nodeId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<ContentVariantSummary>>([]);

    /// <summary>Optional: exposes GET /wadmin/{contentType}/registry endpoints.</summary>
    IAdminRegistryHandler? RegistryHandler { get; }

    bool SupportsVersionHistory => false;

    Task<VersionHistoryViewModel?> GetVersionHistoryViewModelAsync(Guid nodeId, CancellationToken ct = default)
        => Task.FromResult<VersionHistoryViewModel?>(null);

    Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => Task.FromResult<object?>(null);

    Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(false);

    /// <summary>The reason <see cref="TryDeleteVersionAsync"/> gives when a delete was simply not possible.</summary>
    const string VersionNotDeletedMessage = "The version could not be deleted. The latest version is always kept, and a published version must be unpublished first.";

    /// <summary>
    /// <see cref="DeleteVersionAsync"/> with the reason a delete was refused (e.g. the version is part of
    /// page history), for the admin UI and MCP to show.
    /// </summary>
    async Task<(bool Success, string? ErrorMessage)> TryDeleteVersionAsync(Guid id, CancellationToken ct = default)
        => await DeleteVersionAsync(id, ct) ? (true, null) : (false, VersionNotDeletedMessage);
}
