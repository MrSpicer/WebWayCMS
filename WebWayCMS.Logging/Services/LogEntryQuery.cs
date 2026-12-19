using Microsoft.Extensions.Logging;

namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// Filters and paging for <see cref="ILogEntryStore.ListAsync"/>. Every filter is optional; results are newest
/// first. <see cref="Normalized"/> clamps the paging.
/// </summary>
public sealed record LogEntryQuery
{
    /// <summary>The page size used when none (or a non-positive one) is given.</summary>
    public const int DefaultTake = 50;

    /// <summary>The largest page a query returns.</summary>
    public const int MaxTake = 200;

    /// <summary>Only entries at this level or above.</summary>
    public LogLevel? MinimumLevel { get; init; }

    /// <summary>Only entries at or after this instant.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Only entries at or before this instant.</summary>
    public DateTimeOffset? To { get; init; }

    /// <summary>Case-insensitive text matched against the message, the exception and the category.</summary>
    public string? Text { get; init; }

    /// <summary>Case-insensitive text matched against the category only.</summary>
    public string? Category { get; init; }

    /// <summary>Only entries logged for this site (site Admin scoping); null includes every site.</summary>
    public Guid? SiteId { get; init; }

    /// <summary>Only entries logged for this tenant; null includes every tenant.</summary>
    public Guid? TenantId { get; init; }

    /// <summary>How many matching entries to skip.</summary>
    public int Skip { get; init; }

    /// <summary>How many entries to return (<see cref="DefaultTake"/> when not positive, at most <see cref="MaxTake"/>).</summary>
    public int Take { get; init; } = DefaultTake;

    /// <summary>This query with <see cref="Skip"/> at least 0, <see cref="Take"/> in 1..<see cref="MaxTake"/>, and blank text filters dropped.</summary>
    public LogEntryQuery Normalized() => this with
    {
        Skip = Math.Max(0, Skip),
        Take = Take <= 0 ? DefaultTake : Math.Min(Take, MaxTake),
        Text = string.IsNullOrWhiteSpace(Text) ? null : Text.Trim(),
        Category = string.IsNullOrWhiteSpace(Category) ? null : Category.Trim()
    };
}
