namespace WebWayCMS.Mcp;

/// <summary>A page of the recycle bin, newest first; <see cref="Total"/> counts every match.</summary>
public sealed record McpRecycleBinPage(IReadOnlyList<McpRecycleBinEntry> Items, int Total, int Skip, int Take);
