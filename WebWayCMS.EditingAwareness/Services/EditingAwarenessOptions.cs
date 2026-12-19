namespace WebWayCMS.Data.Services.Editing;

/// <summary>
/// Concurrent editing awareness settings, bound from the "EditingAwareness" configuration section (admin mode).
/// An open editor sends a heartbeat every <see cref="HeartbeatSeconds"/>; it counts as present until
/// <see cref="PresenceExpirySeconds"/> after its last one. Change rows are kept for <see cref="ActivityRetention"/>
/// and both tables are pruned every <see cref="PruneInterval"/>. Checked at startup (<see cref="IsValid"/>).
/// </summary>
public sealed class EditingAwarenessOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "EditingAwareness";

    public const int MinHeartbeatSeconds = 5;
    public const int MaxHeartbeatSeconds = 120;
    public const int MaxPresenceExpirySeconds = 600;

    public static readonly TimeSpan MinActivityRetention = TimeSpan.FromHours(1);
    public static readonly TimeSpan MaxActivityRetention = TimeSpan.FromDays(90);
    public static readonly TimeSpan MinPruneInterval = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan MaxPruneInterval = TimeSpan.FromDays(1);

    /// <summary>Whether editors send heartbeats and see each other. Defaults to true.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Seconds between an open editor's heartbeats. Defaults to 15.</summary>
    public int HeartbeatSeconds { get; set; } = 15;

    /// <summary>Seconds after its last heartbeat an editor stops counting as present. Defaults to 45.</summary>
    public int PresenceExpirySeconds { get; set; } = 45;

    /// <summary>How long change rows are kept. Defaults to 7 days.</summary>
    public TimeSpan ActivityRetention { get; set; } = TimeSpan.FromDays(7);

    /// <summary>How often expired presence and old change rows are removed. Defaults to 10 minutes.</summary>
    public TimeSpan PruneInterval { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>The presence expiry as a span.</summary>
    public TimeSpan PresenceExpiry => TimeSpan.FromSeconds(PresenceExpirySeconds);

    /// <summary>Whether every value is within its bounds, and the expiry is longer than the heartbeat.</summary>
    public bool IsValid() =>
        HeartbeatSeconds is >= MinHeartbeatSeconds and <= MaxHeartbeatSeconds
        && PresenceExpirySeconds > HeartbeatSeconds && PresenceExpirySeconds <= MaxPresenceExpirySeconds
        && ActivityRetention >= MinActivityRetention && ActivityRetention <= MaxActivityRetention
        && PruneInterval >= MinPruneInterval && PruneInterval <= MaxPruneInterval;
}
