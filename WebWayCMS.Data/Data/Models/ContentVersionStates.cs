namespace WebWayCMS.Data.Models;

/// <summary>What a version's state means for publishing.</summary>
public static class ContentVersionStates
{
    /// <summary>
    /// Whether a current draft in <paramref name="state"/> holds changes not yet live: a draft, one in review or one
    /// approved (each may be published, or scheduled).
    /// </summary>
    public static bool IsPending(ContentVersionState state)
        => state is ContentVersionState.Draft or ContentVersionState.InReview or ContentVersionState.Approved;
}
