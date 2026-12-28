using System.Text.Json;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>
/// Everything a caller without the admin's screens may do with content, for every content type: the MCP tools and the
/// management API both answer from it. It resolves the type's <see cref="IAdminCrudHandler"/>, selects the variant, checks the
/// caller's rights and leaves out what they may not view. It knows neither HTTP nor MCP, and a refusal is a result, never an
/// exception.
/// </summary>
/// <remarks>
/// Each operation runs in the variant its caller names, the default one included, whatever variant the request already
/// selected (the admin's language cookie). A read sees only what the caller may view.
/// </remarks>
public interface IContentOperations
{
    // ─── types ──────────────────────────────────────────────────────────────

    /// <summary>Every content type, and the admin surfaces over other tables.</summary>
    IReadOnlyList<ContentTypeInfo> ListTypes();

    /// <summary>The fields a create or update of the type takes.</summary>
    Task<ContentOperationResult<ContentTypeDescription>> DescribeTypeAsync(ContentOperationCaller caller, string contentType, CancellationToken ct = default);

    /// <summary>The type's registry entries (widgets, page types).</summary>
    Task<ContentOperationResult<object>> ListRegistryAsync(ContentOperationCaller caller, string contentType, CancellationToken ct = default);

    /// <summary>The settings of one registry entry.</summary>
    Task<ContentOperationResult<object>> GetRegistryEntryAsync(ContentOperationCaller caller, string contentType, string name, CancellationToken ct = default);

    // ─── items ──────────────────────────────────────────────────────────────

    /// <summary>One page of the type's items as <c>{ id, title }</c>, newest first.</summary>
    Task<ContentOperationResult<ContentPage<object>>> ListAsync(ContentOperationCaller caller, string contentType, int skip, int take, CancellationToken ct = default);

    /// <summary>One page of an additional named list of the type.</summary>
    Task<ContentOperationResult<ContentPage<object>>> ListSecondaryAsync(
        ContentOperationCaller caller, string contentType, string key, int skip, int take, CancellationToken ct = default);

    /// <summary>An item's form.</summary>
    Task<ContentOperationResult<object>> GetAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    /// <summary>
    /// The version number of the item's current draft in the caller's variant, as its form carries it; null when the item, or
    /// its form's version, is not known. For who just read or wrote the item: it checks no right.
    /// </summary>
    Task<int?> GetVersionNumberAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    /// <summary>Creates an item from <paramref name="fields"/>, under <paramref name="parent"/> when one is given.</summary>
    Task<ContentOperationResult<AdminSaveResult>> CreateAsync(
        ContentOperationCaller caller, string contentType, JsonElement fields, ContentParent? parent = null, CancellationToken ct = default);

    /// <summary>
    /// Changes the fields sent and keeps the rest; refused as stale when <paramref name="expectedVersionNumber"/> is given and
    /// the item has moved past it.
    /// </summary>
    Task<ContentOperationResult<AdminSaveResult>> UpdateAsync(
        ContentOperationCaller caller, string contentType, Guid id, JsonElement fields, int? expectedVersionNumber = null, CancellationToken ct = default);

    /// <summary>
    /// Deletes an item with what it contains, or, in a non-default variant, only that translation (a zone item is removed in
    /// the variant instead).
    /// </summary>
    Task<ContentOperationResult<ContentDeletion>> DeleteAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    /// <summary>Publishes the item's current draft.</summary>
    Task<ContentOperationResult<AdminSaveResult>> PublishAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    /// <summary>Takes the item off the site.</summary>
    Task<ContentOperationResult<AdminSaveResult>> UnpublishAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    /// <summary>Moves the item's current draft through review: <paramref name="action"/> is submit, approve or reject.</summary>
    Task<ContentOperationResult<AdminSaveResult>> ReviewAsync(
        ContentOperationCaller caller, string contentType, Guid id, string? action, string? reason, CancellationToken ct = default);

    /// <summary>The item's draft and published state, and its variants.</summary>
    Task<ContentOperationResult<ContentItemState>> GetStateAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    /// <summary>
    /// Starts the caller's variant of the item from <paramref name="sourceVersionId"/>, or the default variant's current draft.
    /// </summary>
    Task<ContentOperationResult<AdminSaveResult>> CreateVariantAsync(
        ContentOperationCaller caller, string contentType, Guid id, Guid? sourceVersionId = null, CancellationToken ct = default);

    /// <summary>Deletes the caller's variant of the item.</summary>
    Task<ContentOperationResult<AdminSaveResult>> DeleteVariantAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    // ─── children ───────────────────────────────────────────────────────────

    /// <summary>The items of <paramref name="childType"/> under <paramref name="parent"/>, by position.</summary>
    Task<ContentOperationResult<IReadOnlyList<RelatedChild>>> ListChildrenAsync(
        ContentOperationCaller caller, ContentParent parent, string childType, CancellationToken ct = default);

    /// <summary>Puts the children in the order of <paramref name="orderedIds"/> (each child once).</summary>
    Task<ContentOperationResult<bool>> ReorderChildrenAsync(
        ContentOperationCaller caller, ContentParent parent, string childType, IReadOnlyList<Guid> orderedIds, CancellationToken ct = default);

    /// <summary>Moves an item under <paramref name="target"/>, at <paramref name="position"/> when the relation is ordered.</summary>
    Task<ContentOperationResult<bool>> MoveAsync(
        ContentOperationCaller caller, ContentParent target, string childType, Guid id, int? position = null, int? expectedVersionNumber = null,
        CancellationToken ct = default);

    // ─── versions ───────────────────────────────────────────────────────────

    /// <summary>The item's version history in the caller's variant.</summary>
    Task<ContentOperationResult<VersionHistoryViewModel>> ListVersionsAsync(ContentOperationCaller caller, string contentType, Guid id, CancellationToken ct = default);

    /// <summary>The form of one version.</summary>
    Task<ContentOperationResult<object>> GetVersionAsync(ContentOperationCaller caller, string contentType, Guid versionId, CancellationToken ct = default);

    /// <summary>
    /// Restores a version as a new draft; refused as stale when <paramref name="expectedVersionNumber"/> is given and the item
    /// has moved past it.
    /// </summary>
    Task<ContentOperationResult<AdminSaveResult>> RestoreVersionAsync(
        ContentOperationCaller caller, string contentType, Guid versionId, int? expectedVersionNumber = null, CancellationToken ct = default);

    /// <summary>Deletes one version for good; the latest one is always kept.</summary>
    Task<ContentOperationResult<ContentDeletion>> DeleteVersionAsync(ContentOperationCaller caller, string contentType, Guid versionId, CancellationToken ct = default);

    // ─── recycle bin ────────────────────────────────────────────────────────

    /// <summary>One page of the site's recycle bin, newest first.</summary>
    Task<ContentOperationResult<DeletedContentPage>> ListDeletedAsync(
        ContentOperationCaller caller, string? contentType, int skip, int take, CancellationToken ct = default);

    /// <summary>
    /// Brings an entry back; <paramref name="newParentId"/> or <paramref name="toTopLevel"/> places it when its parent is gone.
    /// </summary>
    Task<ContentOperationResult<RestoredContent>> RestoreDeletedAsync(
        ContentOperationCaller caller, Guid entryId, Guid? newParentId = null, bool toTopLevel = false, CancellationToken ct = default);

    /// <summary>Deletes an entry for good.</summary>
    Task<ContentOperationResult<ContentDeletion>> PurgeDeletedAsync(ContentOperationCaller caller, Guid entryId, CancellationToken ct = default);

    /// <summary>Deletes every entry of the site's bin for good.</summary>
    Task<ContentOperationResult<RecycleBinPurge>> EmptyRecycleBinAsync(ContentOperationCaller caller, CancellationToken ct = default);
}
