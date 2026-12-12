namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// A content action that committed: the request and every store write it committed (a page publish lists the
/// page, its route items and each zone item it put live).
/// </summary>
/// <param name="Request">The action and its actor.</param>
/// <param name="Changes">The committed writes, in commit order; never empty.</param>
/// <param name="OccurredUtc">When the event was raised.</param>
/// <param name="IsGated">
/// False for writes committed outside any gated action (an entry point that does not pass the gate yet, logged as
/// a warning): their request is reconstructed from the write, with the actor of the moment.
/// </param>
public sealed record ContentLifecycleEvent(
    ContentLifecycleRequest Request,
    IReadOnlyList<ContentChange> Changes,
    DateTime OccurredUtc,
    bool IsGated = true);
