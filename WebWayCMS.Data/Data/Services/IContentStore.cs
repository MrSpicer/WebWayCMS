using System.Linq.Expressions;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The single write/read engine for a versioned content type. Replaces the per-type services and the
/// old copy-on-write <c>ContentService&lt;T&gt;</c>.
/// </summary>
public interface IContentStore<T> where T : class, IVersionedContent
{
    // read-context aware (public rendering path)
    Task<T?> GetAsync(Guid nodeId, CancellationToken ct = default);
    Task<List<T>> GetAllAsync(CancellationToken ct = default);
    Task<T?> GetBySlugAsync(string slug, CancellationToken ct = default);

    /// <summary>The items at the read context that match <paramref name="predicate"/>, newest first.</summary>
    Task<List<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    /// <summary>
    /// The items whose read-context version has relation <paramref name="name"/> to
    /// <paramref name="targetNodeId"/>, by that relation's ordinal, then newest first.
    /// </summary>
    Task<List<T>> FindRelatedAsync(string name, Guid targetNodeId, CancellationToken ct = default);

    // version-explicit (admin/history)
    Task<T?> GetVersionAsync(Guid versionId, CancellationToken ct = default);
    /// <summary>Every version of the node, newest first, but a translation's in the recycle bin.</summary>
    Task<List<T>> GetAllVersionsAsync(Guid nodeId, CancellationToken ct = default);

    // current-draft reads (admin editing/listing)
    Task<T?> GetCurrentDraftAsync(Guid nodeId, CancellationToken ct = default);
    Task<T?> GetCurrentDraftBySlugAsync(string slug, CancellationToken ct = default);
    Task<List<T>> GetAllCurrentDraftsAsync(CancellationToken ct = default);
    Task<HashSet<Guid>> GetPublishedNodeIdsAsync(CancellationToken ct = default);

    /// <summary>The current drafts that match <paramref name="predicate"/>, newest first.</summary>
    Task<List<T>> FindCurrentDraftsAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    /// <summary>The current drafts with relation <paramref name="name"/> to <paramref name="targetNodeId"/>, by ordinal, then newest first.</summary>
    Task<List<T>> FindCurrentDraftsRelatedAsync(string name, Guid targetNodeId, CancellationToken ct = default);

    /// <summary>The current drafts with no relation <paramref name="name"/> (e.g. root pages: no parent), newest first.</summary>
    Task<List<T>> FindCurrentDraftsWithoutRelationAsync(string name, CancellationToken ct = default);

    /// <summary>One page of <see cref="GetAllCurrentDraftsAsync"/> (newest first), with the total.</summary>
    Task<ContentPage<T>> GetCurrentDraftsPageAsync(int skip, int take, CancellationToken ct = default);

    /// <summary>One page of <see cref="FindCurrentDraftsRelatedAsync"/> (by ordinal, then newest first), with the total.</summary>
    Task<ContentPage<T>> FindCurrentDraftsRelatedPageAsync(string name, Guid targetNodeId, int skip, int take, CancellationToken ct = default);

    /// <summary>One page of <see cref="FindCurrentDraftsWithoutRelationAsync"/> (newest first), with the total.</summary>
    Task<ContentPage<T>> FindCurrentDraftsWithoutRelationPageAsync(string name, int skip, int take, CancellationToken ct = default);

    /// <summary>The current drafts with relation <paramref name="name"/> to any of <paramref name="targetNodeIds"/>, newest first.</summary>
    Task<List<T>> FindCurrentDraftsRelatedToAnyAsync(string name, IReadOnlyCollection<Guid> targetNodeIds, CancellationToken ct = default);

    /// <summary>
    /// Each item's current draft in the best variant of the ambient write variant's fallback chain (itself, its
    /// culture without the segment, its enabled parent cultures, the default), newest first.
    /// </summary>
    Task<List<T>> GetAllCurrentDraftsInChainAsync(CancellationToken ct = default);

    /// <summary>One page of <see cref="GetAllCurrentDraftsInChainAsync"/> (newest first), with the total.</summary>
    Task<ContentPage<T>> GetCurrentDraftsInChainPageAsync(int skip, int take, CancellationToken ct = default);

    /// <summary>The current drafts in the ambient write variant's fallback chain with relation <paramref name="name"/> to any of <paramref name="targetNodeIds"/>, newest first.</summary>
    Task<List<T>> FindCurrentDraftsRelatedToAnyInChainAsync(string name, IReadOnlyCollection<Guid> targetNodeIds, CancellationToken ct = default);

    /// <summary>One page of the chain's current drafts with no relation <paramref name="name"/> (e.g. root pages), newest first.</summary>
    Task<ContentPage<T>> FindCurrentDraftsWithoutRelationInChainPageAsync(string name, int skip, int take, CancellationToken ct = default);

    /// <summary>
    /// The chain twin of <see cref="FindCurrentDraftsRelatedAsync"/>: each related item's current draft in the best
    /// variant of the ambient write variant's fallback chain that has one, by ordinal, then newest first.
    /// </summary>
    Task<List<T>> FindCurrentDraftsRelatedInChainAsync(string name, Guid targetNodeId, CancellationToken ct = default);

    /// <summary>One page of <see cref="FindCurrentDraftsRelatedInChainAsync"/> (by ordinal, then newest first), with the total.</summary>
    Task<ContentPage<T>> FindCurrentDraftsRelatedInChainPageAsync(string name, Guid targetNodeId, int skip, int take, CancellationToken ct = default);

    /// <summary>Counts the current drafts' relation <paramref name="name"/> rows, grouped by target node.</summary>
    Task<Dictionary<Guid, int>> CountCurrentDraftsByRelationAsync(string name, CancellationToken ct = default);

    /// <summary>
    /// The chain twin of <see cref="CountCurrentDraftsByRelationAsync"/>: counts the fallback chain's current drafts
    /// (one per node, the best variant that has one), so a list's child count matches what its chain-read list shows.
    /// </summary>
    Task<Dictionary<Guid, int>> CountCurrentDraftsByRelationInChainAsync(string name, CancellationToken ct = default);

    /// <summary>Counts the current drafts grouped by <paramref name="keySelector"/>.</summary>
    Task<Dictionary<TKey, int>> CountCurrentDraftsByAsync<TKey>(Expression<Func<T, TKey>> keySelector, CancellationToken ct = default)
        where TKey : notnull;

    // writes
    Task<ContentWriteResult> SaveDraftAsync(T entity, int? expectedVersionNumber, CancellationToken ct = default);
    // creates the item's first draft on a node with a caller-chosen id (a deterministic id, so the node's
    // primary key enforces uniqueness); fails with AlreadyExistsMessage when that node already exists
    Task<ContentWriteResult> CreateWithNodeIdAsync(T entity, Guid nodeId, CancellationToken ct = default);
    Task<ContentWriteResult> PublishAsync(Guid nodeId, CancellationToken ct = default);
    Task<ContentWriteResult> UnpublishAsync(Guid nodeId, CancellationToken ct = default);
    // moves the current draft between Draft, InReview and Approved (Submit, Approve, Reject; a reject's reason is added to
    // its change note); fails when the draft is not in a state the action starts from
    Task<ContentWriteResult> ReviewAsync(Guid nodeId, ContentLifecycleAction action, string? reason = null, CancellationToken ct = default);
    Task<ContentWriteResult> RevertPublishAsync(Guid nodeId, Guid publishedVersionId, Guid displacedVersionId, CancellationToken ct = default);
    Task<ContentWriteResult> RestoreAsync(Guid versionId, CancellationToken ct = default);

    // starts (or returns) a variant's current draft, copied from an optional source version of the node (by
    // convention the default variant's current draft)
    Task<ContentWriteResult> CreateVariantAsync(
        Guid nodeId, Variants.ContentVariant variant, Guid? sourceVersionId = null, CancellationToken ct = default);

    // deletes every version of one variant; refuses the default variant and a live one, with a distinct message
    Task<ContentWriteResult> DeleteVariantAsync(Guid nodeId, Variants.ContentVariant variant, CancellationToken ct = default);

    Task<bool> DeleteAsync(Guid nodeId, bool softDelete, CancellationToken ct = default);
    Task<bool> DeleteVersionAsync(Guid versionId, CancellationToken ct = default);
}
