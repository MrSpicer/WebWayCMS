namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// Where database log entries are kept and read back. The shipped implementation is <see cref="EfLogEntryStore"/>
/// (the CMS database through EF Core); a host can register another to keep logs elsewhere. The admin log viewer and
/// the MCP log tools read only through this interface.
/// </summary>
public interface ILogEntryStore
{
    /// <summary>Persists <paramref name="entries"/> in one write.</summary>
    Task WriteAsync(IReadOnlyList<CmsLogEntry> entries, CancellationToken ct = default);

    /// <summary>One page of the entries matching <paramref name="query"/>, newest first.</summary>
    Task<LogEntryPage> ListAsync(LogEntryQuery query, CancellationToken ct = default);

    /// <summary>The entry with <paramref name="id"/>, or null.</summary>
    Task<StoredLogEntry?> GetAsync(long id, CancellationToken ct = default);

    /// <summary>
    /// Deletes every entry whose <c>TimestampUtc</c> is before <paramref name="cutoffUtc"/>, in batches (each its own
    /// transaction). Returns how many were deleted.
    /// </summary>
    Task<int> DeleteBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default);
}
