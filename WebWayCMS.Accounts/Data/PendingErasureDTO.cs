namespace WebWayCMS.Data.Models;

/// <summary>
/// One user whose erasure started but has not finished: at least one tenant database could not be reached. The account
/// stays locked and its data in the catalog is kept until every tenant's data is erased; the retry service tries again
/// until it succeeds, then removes this row.
/// </summary>
public record PendingErasureDTO
{
    /// <summary>The user to erase (PK, a catalog Identity user id, no foreign key: the row outlives the user's deletion).</summary>
    public string UserId { get; set; } = string.Empty;

    public DateTime RequestedUtc { get; set; }

    public DateTime? LastAttemptUtc { get; set; }
}
