namespace WebWayCMS.Data.Services.PageSets;

/// <summary>Where page, page layout and zone writes report their changes; passes them to every <see cref="IPageSetChangeHandler"/>.</summary>
public interface IPageSetRecorder
{
    /// <summary>The drafts of the set rooted at <paramref name="rootNodeId"/> changed.</summary>
    Task RecordDraftAsync(Guid rootNodeId, string note, CancellationToken ct = default);

    /// <summary>What is live for the set may have changed.</summary>
    Task RecordPublishedAsync(Guid rootNodeId, CancellationToken ct = default);
}
