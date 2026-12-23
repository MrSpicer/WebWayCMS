namespace WebWayCMS.Mcp;

/// <summary>How many entries an empty deleted for good, and how many stayed (not allowed, or a type not installed).</summary>
public sealed record McpEmptyRecycleBinResult(int Purged, int Kept);
