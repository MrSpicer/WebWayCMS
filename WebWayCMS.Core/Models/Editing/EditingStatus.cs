namespace WebWayCMS.Models.Editing;

/// <summary>A heartbeat's answer: who else is here, what changed since the screen's cursor, the new cursor.</summary>
/// <param name="Editors">The other open editors in the screen's group.</param>
/// <param name="Changes">The changes after the cursor, oldest first (the screen's own changes left out).</param>
/// <param name="Cursor">The cursor to send with the next heartbeat.</param>
/// <param name="ServerUtc">The server's clock, so the client can show relative times.</param>
public sealed record EditingStatus(
    IReadOnlyList<EditingPresenceEntry> Editors,
    IReadOnlyList<EditingChangeEntry> Changes,
    long Cursor,
    DateTime ServerUtc);
