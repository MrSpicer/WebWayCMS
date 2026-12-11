namespace WebWayCMS.Mcp;

/// <summary>One log entry, as reported by <c>list_logs</c> / <c>get_log</c>.</summary>
public sealed record McpLogEntry(
    long Id,
    DateTimeOffset Timestamp,
    string Level,
    string Message,
    string? MessageTemplate,
    string? Exception,
    bool ExceptionTruncated,
    string? Category,
    string? RequestPath,
    string? TraceId,
    string? MachineName,
    IReadOnlyDictionary<string, string?>? Properties);
