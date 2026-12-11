namespace WebWayCMS.Data.Models;

/// <summary>
/// A persisted log entry (table <c>LogEntries</c>), written by <see cref="Services.Logging.EfLogEntryStore"/>.
/// Not versioned and never a public change. Rows are never pruned by the CMS.
/// </summary>
public record LogEntryDTO
{
    public long Id { get; set; }

    public DateTime TimestampUtc { get; set; }

    /// <summary>The level's name (<c>Warning</c>, <c>Error</c>, …), for display.</summary>
    public string Level { get; set; } = string.Empty;

    /// <summary>The level's numeric value on the .NET logging scale, for the minimum-level filter.</summary>
    public int LevelValue { get; set; }

    public string Message { get; set; } = string.Empty;

    public string? MessageTemplate { get; set; }

    public string? Exception { get; set; }

    public string? Category { get; set; }

    public string? RequestPath { get; set; }

    public string? TraceId { get; set; }

    public string? MachineName { get; set; }

    /// <summary>The entry's remaining properties as a JSON object of strings.</summary>
    public string? PropertiesJson { get; set; }
}
