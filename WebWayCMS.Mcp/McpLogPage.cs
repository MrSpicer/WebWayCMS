namespace WebWayCMS.Mcp;

/// <summary>One page of <c>list_logs</c>: the entries (newest first) and the total that matched.</summary>
public sealed record McpLogPage(IReadOnlyList<McpLogEntry> Items, int Total, int Skip, int Take);
