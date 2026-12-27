namespace WebWayCMS.Services.ContentOperations;

/// <summary>How many entries an empty deleted for good, and how many stayed (not allowed, or a type not installed).</summary>
public sealed record RecycleBinPurge(int Purged, int Kept);
