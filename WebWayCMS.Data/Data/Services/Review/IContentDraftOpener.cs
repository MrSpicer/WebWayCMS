namespace WebWayCMS.Data.Services.Review;

/// <summary>
/// Puts a page or page layout whose widgets changed back up for approval, when its type needs it
/// (<see cref="IContentReviewPolicy"/>): its widgets are approved and published with it.
/// </summary>
public interface IContentDraftOpener
{
    /// <summary>
    /// Gives <paramref name="nodeId"/> a new draft (a copy of its current one, noted with <paramref name="note"/>) unless its
    /// current draft is already an unapproved draft; nothing for a type that needs no approval. Runs inside the widget's write.
    /// </summary>
    Task OpenAsync(Guid nodeId, string note, CancellationToken ct = default);
}
