namespace WebWayCMS.Data.Services;

/// <summary>How many blobs the media catalog holds and their combined size in bytes.</summary>
public sealed record MediaLibrarySummary(int Count, long TotalBytes);
