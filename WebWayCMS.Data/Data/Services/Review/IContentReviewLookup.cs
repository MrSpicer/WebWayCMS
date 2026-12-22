using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Review;

/// <summary>Which items' current drafts are in review or approved, for the admin's status badges (one query per request).</summary>
public interface IContentReviewLookup
{
    /// <summary>
    /// <see cref="ContentVersionState.InReview"/> or <see cref="ContentVersionState.Approved"/> when the item's current draft in
    /// the ambient variant is; otherwise null.
    /// </summary>
    Task<ContentVersionState?> GetAsync(Guid nodeId, CancellationToken ct = default);
}
