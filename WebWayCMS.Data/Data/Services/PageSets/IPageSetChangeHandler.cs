namespace WebWayCMS.Data.Services.PageSets;

/// <summary>
/// Told after every change to a page set (a page or page layout plus the items in its zone tree) and after every
/// publish of one, once it committed and still inside the writer's change set. A failure is logged and never fails
/// the write.
/// </summary>
public interface IPageSetChangeHandler
{
    /// <summary>The set's drafts changed; <paramref name="note"/> says how ("Page edited").</summary>
    Task DraftChangedAsync(Guid rootNodeId, string note, CancellationToken ct = default);

    /// <summary>The set was published or unpublished in whole or in part: what is live may have changed.</summary>
    Task PublishedAsync(Guid rootNodeId, CancellationToken ct = default);
}
