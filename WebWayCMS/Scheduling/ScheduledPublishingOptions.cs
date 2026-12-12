namespace WebWayCMS.Scheduling;

/// <summary>
/// Scheduled publishing configuration, bound from the "Scheduling" configuration section. Admin mode only: the
/// admin host carries out the publication dates and end dates of content (a rendering-only host sees the result
/// through the cache generation poll).
/// </summary>
public sealed class ScheduledPublishingOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Scheduling";

    /// <summary>Whether the admin host publishes and unpublishes on schedule. Defaults to true.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// How often due schedules are looked for: an item goes live (or comes down) within one interval of its date.
    /// Between 5 seconds and 1 hour. Defaults to 60 seconds.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(60);
}
