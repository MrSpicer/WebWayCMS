namespace WebWayCMS.Data.Services.Logging;

/// <summary>A persisted log entry: the store's id plus the entry.</summary>
/// <param name="Id">The store-assigned id.</param>
/// <param name="Entry">The entry.</param>
public sealed record StoredLogEntry(long Id, CmsLogEntry Entry);
