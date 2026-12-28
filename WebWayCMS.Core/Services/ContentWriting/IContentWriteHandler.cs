using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Services.ContentWriting;

/// <summary>
/// The write side of one content type: loads and saves its upsert view model, publishes, restores and deletes,
/// every write through the content lifecycle gate. It is what the content seeder, the scheduler and the relation
/// engine dispatch to, and what the type's <see cref="IAdminCrudHandler"/> delegates to, so a type has one write
/// path. Registered in every host (<see cref="IContentWriteHandlerRegistry"/>); it knows nothing of admin screens.
/// </summary>
public interface IContentWriteHandler
{
    /// <summary>Key that identifies this content type (its admin URL segment), e.g. "contentblocks", "pages".</summary>
    string ContentType { get; }

    string DisplayName { get; }

    /// <summary>
    /// Whether this handler edits a content type (a key registered with a content store, so it has content nodes
    /// and a content type registration). False for admin surfaces over other tables (CMS routes, form
    /// components), which boot validation and the content type registry then leave alone.
    /// </summary>
    bool IsContentType => true;

    /// <summary>Whether this content type can be explicitly published/unpublished.</summary>
    bool SupportsPublishing => true;

    /// <summary>
    /// Whether a delete removes the item (an inactive version in the selected variant, restorable) instead of deleting
    /// it: content zone items. A delete in a non-default variant then removes the item there through
    /// <see cref="TryDeleteAsync"/> rather than deleting that variant (deleting a variant stays the explicit
    /// <see cref="DeleteVariantAsync"/>, e.g. MCP <c>delete_variant</c>).
    /// </summary>
    bool DeleteRemovesItem => false;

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
        => Task.FromResult(AdminSaveResult.NotSupported("Publishing is not supported."));

    Task<AdminSaveResult> UnpublishAsync(Guid nodeId, CancellationToken ct = default)
        => Task.FromResult(AdminSaveResult.NotSupported("Unpublishing is not supported."));

    /// <summary>
    /// Submits, approves or rejects the item's current draft (<paramref name="action"/>) through the lifecycle gate; a
    /// rejection's <paramref name="reason"/> is added to the draft's change note.
    /// </summary>
    Task<AdminSaveResult> ReviewAsync(Guid nodeId, ContentLifecycleAction action, string? reason = null, CancellationToken ct = default)
        => Task.FromResult(AdminSaveResult.NotSupported("Review is not supported."));

    /// <summary>
    /// Gives the item a new draft (a copy of its current one, noted with <paramref name="note"/>) unless its current draft is
    /// already an unapproved draft: its widgets changed, and they are approved with it (<see cref="Data.Services.Review.IContentDraftOpener"/>).
    /// Runs inside the widget's write.
    /// </summary>
    Task OpenDraftForReviewAsync(Guid nodeId, string note, CancellationToken ct = default) => Task.CompletedTask;

    Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, CancellationToken ct = default)
        => Task.FromResult(AdminSaveResult.NotSupported("Restoring versions is not supported."));

    /// <summary>
    /// <see cref="RestoreVersionAsync(Guid, CancellationToken)"/>, refused when the item's current version is
    /// no longer <paramref name="expectedVersionNumber"/> (the admin history page and MCP
    /// <c>restore_child_version</c> pass what they last read). The default ignores the expected version.
    /// </summary>
    Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, int? expectedVersionNumber, CancellationToken ct = default)
        => RestoreVersionAsync(versionId, ct);

    /// <summary>A restore's error when the version does not exist.</summary>
    const string VersionNotFoundMessage = "Version not found.";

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
        => Task.FromResult(AdminSaveResult.NotSupported("Creating variants is not supported for this content type."));

    /// <summary>Deletes every version of one variant (never the default, never a live one).</summary>
    Task<AdminSaveResult> DeleteVariantAsync(Guid nodeId, string culture, string segment, CancellationToken ct = default)
        => Task.FromResult(AdminSaveResult.NotSupported("Deleting variants is not supported for this content type."));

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

    /// <summary>
    /// Where a create puts the new item, as its save names it to the lifecycle gate: the item it goes in
    /// (<see cref="Data.Services.Lifecycle.ContentOperation.ParentNodeId"/>) and its component, both null for a type whose
    /// save names neither. A check made before the save asks with it, so that both ask the same question.
    /// </summary>
    (Guid? ParentNodeId, string? ComponentKey) CreateTargetOf(object model) => (null, null);

    /// <summary>Whether a delete moves the item to the recycle bin; false when it removes it for good.</summary>
    bool UsesRecycleBin => false;
}
