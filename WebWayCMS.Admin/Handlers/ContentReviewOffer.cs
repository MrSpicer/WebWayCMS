namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>Which review actions an item's edit form offers (see <see cref="ContentReviewActions"/>).</summary>
/// <param name="Submit">Save and Submit: save the draft and send it for approval.</param>
/// <param name="Approve">Approve the current draft.</param>
/// <param name="Reject">Send the current draft back to Draft.</param>
/// <param name="HidePublish">The type needs approval and the user may not publish the draft a save starts: no Save and Publish.</param>
public sealed record ContentReviewOffer(bool Submit, bool Approve, bool Reject, bool HidePublish)
{
    /// <summary>No review actions: the type needs no approval and the draft is not in review.</summary>
    public static ContentReviewOffer None { get; } = new(false, false, false, false);
}
