namespace WebWayCMS.Data.Services.PageSets;

/// <summary>
/// Looks up recorded page-set states for the history preview (<c>/_preview/{page}/history/{entry}</c>). Optional: with
/// none registered that URL is not found.
/// </summary>
public interface IPageSetSnapshotSource
{
    /// <summary>The recorded state, or null when it does not exist.</summary>
    Task<PageSetSnapshotReference?> FindAsync(Guid snapshotId, CancellationToken ct = default);

    /// <summary>
    /// The read filter that renders the state: the page and every node now or then in its zone tree are pinned to the
    /// captured versions (so a later item is hidden); all else reads published. Null when it does not exist.
    /// </summary>
    Task<ContentReadSnapshot?> GetReadSnapshotAsync(Guid snapshotId, CancellationToken ct = default);
}
