namespace WebWayCMS.Data.Services.Logging;

/// <summary>One page of a log query: the entries (newest first) and the total that matched.</summary>
/// <param name="Items">The page's entries, newest first.</param>
/// <param name="Total">How many entries matched the query in all.</param>
public sealed record LogEntryPage(IReadOnlyList<StoredLogEntry> Items, int Total);
