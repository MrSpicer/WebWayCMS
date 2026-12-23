using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>
/// Where open editor screens are kept between heartbeats. Shared by every admin host (it lives in the database by
/// default, <see cref="EfEditorPresenceStore"/>), so editors on different hosts see each other; a host may register
/// its own store.
/// </summary>
public interface IEditorPresenceStore
{
    /// <summary>
    /// Records a heartbeat: inserts the session's row or moves it to the beat's item and time. False when the session
    /// id belongs to another user (nothing is written).
    /// </summary>
    Task<bool> BeatAsync(EditorPresenceBeat beat, CancellationToken ct = default);

    /// <summary>Removes the user's session (the editor page closed). Nothing happens for another user's session.</summary>
    Task LeaveAsync(Guid sessionId, string userId, CancellationToken ct = default);

    /// <summary>
    /// The sessions seen at or after <paramref name="seenSinceUtc"/> whose item or root is one of
    /// <paramref name="nodeIds"/>, oldest first. Every live session when <paramref name="nodeIds"/> is null.
    /// </summary>
    Task<IReadOnlyList<EditorPresenceDTO>> ListActiveAsync(IReadOnlyCollection<Guid>? nodeIds, DateTime seenSinceUtc, CancellationToken ct = default);

    /// <summary>Removes the sessions last seen before <paramref name="beforeUtc"/>; returns how many.</summary>
    Task<int> PruneAsync(DateTime beforeUtc, CancellationToken ct = default);

    /// <summary>Every presence row of <paramref name="userId"/>, oldest first.</summary>
    Task<IReadOnlyList<EditorPresenceDTO>> ListForUserAsync(string userId, CancellationToken ct = default);

    /// <summary>Removes every presence row of <paramref name="userId"/>; returns how many.</summary>
    Task<int> DeleteForUserAsync(string userId, CancellationToken ct = default);
}
