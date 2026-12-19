namespace WebWayCMS.Data.Services.Hooks;

/// <summary>What a feature that refers to content versions by id needs to know before they are deleted.</summary>
public interface IContentVersionDeletionHook
{
    /// <summary>
    /// Why a user may not delete the single version <paramref name="versionId"/>, or null. Not asked when a whole
    /// item or variant goes.
    /// </summary>
    Task<string?> RefuseAsync(Guid versionId, CancellationToken ct = default);

    /// <summary>
    /// The versions are about to be deleted. Stage the removal of what refers to them on the request's context; the
    /// store's own save (or transaction) commits both, or neither.
    /// </summary>
    Task DeletingAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct = default);
}
