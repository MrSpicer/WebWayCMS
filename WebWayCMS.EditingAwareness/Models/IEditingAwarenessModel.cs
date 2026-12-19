using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Editing;

/// <summary>
/// Concurrent editing awareness for the admin editor screens: presence (who else has the item open) and the changes
/// made under an open editor. Advisory only: nothing here blocks a write; the save-time version check still decides.
/// </summary>
public interface IEditingAwarenessModel
{
    /// <summary>Whether the feature is on (<see cref="Data.Services.Editing.EditingAwarenessOptions.Enabled"/>).</summary>
    bool Enabled { get; }

    /// <summary>Seconds between an open editor's heartbeats.</summary>
    int HeartbeatSeconds { get; }

    /// <summary>
    /// What a screen on item <paramref name="nodeId"/> reports: its root and the change feed cursor. Call it before the
    /// screen loads its data, so a change racing the load can only show up as a change, never be missed.
    /// </summary>
    Task<EditingScreen> DescribeScreenAsync(string contentType, Guid nodeId, EditorScreen screen, CancellationToken ct = default);

    /// <summary>
    /// Records a heartbeat of <paramref name="userId"/>'s screen and answers who else is here and what changed. Null
    /// when the session id belongs to another user.
    /// </summary>
    Task<EditingStatus?> BeatAsync(string userId, EditingBeatRequest request, CancellationToken ct = default);

    /// <summary>Forgets <paramref name="userId"/>'s screen <paramref name="sessionId"/> (the page closed).</summary>
    Task LeaveAsync(string userId, Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// For a list screen: the open editors per listed item (an editor counts for its item and for its root), at most
    /// <see cref="EditingAwarenessModel.MaxListNodes"/> ids. Items nobody edits are left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<EditingPresenceEntry>>> ListActiveForNodesAsync(
        string userId, IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default);

    /// <summary>Every open editor screen, or those on item <paramref name="nodeId"/> or in its zone tree.</summary>
    Task<IReadOnlyList<EditingSession>> ListActiveAsync(Guid? nodeId, CancellationToken ct = default);
}
