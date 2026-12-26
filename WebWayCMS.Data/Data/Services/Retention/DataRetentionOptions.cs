namespace WebWayCMS.Data.Services.Retention;

/// <summary>
/// The host-level <c>DataRetention</c> section: how often the rules run (<see cref="Interval"/>), and the days each rule keeps,
/// by its key (<c>"DataRetention": { "RecycleBin": 30 }</c>; <c>0</c> keeps forever).
/// </summary>
public sealed class DataRetentionOptions
{
    public const string SectionName = "DataRetention";

    /// <summary>The key of <see cref="Interval"/>.</summary>
    public const string IntervalKey = "Interval";

    /// <summary>The key of <see cref="Enabled"/>; every key but these two names a rule.</summary>
    public const string EnabledKey = "Enabled";

    /// <summary>
    /// Whether this host runs the rules; null (not set) is an admin host only. A rendering-only host that has no admin host
    /// beside it turns it on. A host that prepares no database never runs them.
    /// </summary>
    public bool? Enabled { get; set; }

    /// <summary>How often the rules run; the first run is soon after the host starts.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(6);

    /// <summary>The days set for each rule's key (case ignored).</summary>
    public Dictionary<string, int> Days { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Keys whose value can't be read; the startup check refuses them.</summary>
    public List<string> Invalid { get; } = [];

    /// <summary>The days <paramref name="rule"/> keeps: the host's value, else its default.</summary>
    public int DaysFor(IDataRetentionRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Days.TryGetValue(rule.Key, out var days) ? days : rule.DefaultDays;
    }
}
