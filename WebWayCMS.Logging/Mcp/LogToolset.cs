using System.ComponentModel;
using System.Globalization;

using Microsoft.Extensions.Logging;

using ModelContextProtocol;
using ModelContextProtocol.Server;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Logging;

namespace WebWayCMS.Mcp;

/// <summary>
/// Read-only MCP tools for the application log the CMS keeps in its <see cref="ILogEntryStore"/> (what the admin
/// Logs page shows). Admin only.
/// </summary>
[McpServerToolType]
public sealed class LogToolset
{
    /// <summary>The longest exception text <c>list_logs</c> returns per entry; <c>get_log</c> returns it whole.</summary>
    internal const int ListExceptionLimit = 4096;

    private readonly ILogEntryStore _logs;
    private readonly IMcpCaller _caller;
    private readonly ISiteContext? _siteContext;
    private readonly IPermissionService? _permissions;

    public LogToolset(ILogEntryStore logs, IMcpCaller caller, ISiteContext? siteContext = null, IPermissionService? permissions = null)
    {
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _caller = caller ?? throw new ArgumentNullException(nameof(caller));
        _siteContext = siteContext;
        _permissions = permissions;
    }

    private bool IsSystemAdmin => _caller.User!.HasClaim("wwc:system_admin", "true");

    [McpServerTool(Name = "list_logs", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the application's stored log entries, newest first: time, level, message, source (logger category), request path, trace id, host, and the exception (cut to 4 KB; get_log returns it whole). Only levels at or above the configured DatabaseLogging:MinimumLevel (Warning by default) are stored. Paged: total is the match count.")]
    public async Task<McpLogPage> ListLogs(
        [Description("Only entries at this level or above: trace, debug, information, warning, error or critical.")] string? minLevel = null,
        [Description("Only entries at or after this time (ISO 8601; no offset means UTC).")] string? fromUtc = null,
        [Description("Only entries at or before this time (ISO 8601; no offset means UTC).")] string? toUtc = null,
        [Description("Case-insensitive text matched against the message, the exception and the source.")] string? text = null,
        [Description("Case-insensitive text matched against the source (logger category) only.")] string? category = null,
        [Description("How many to skip (default 0).")] int skip = 0,
        [Description("How many to return (default 50, max 200).")] int take = LogEntryQuery.DefaultTake,
        CancellationToken ct = default)
    {
        await McpToolHelpers.RequirePermissionAsync(_caller, _permissions, LoggingPermissions.View, ct);
        var query = new LogEntryQuery
        {
            MinimumLevel = ParseLevel(minLevel),
            From = ParseTime(fromUtc, nameof(fromUtc)),
            To = ParseTime(toUtc, nameof(toUtc)),
            Text = text,
            Category = category,
            Skip = skip,
            Take = take,
        }.Normalized();
        if (_siteContext != null && !IsSystemAdmin)
        {
            var site = _siteContext.SiteId ?? throw new McpException("No site is set.");
            query = query with { SiteId = site };
        }

        var page = await _logs.ListAsync(query, ct);
        return new McpLogPage(
            page.Items.Select(e => ToMcp(e, ListExceptionLimit, includeProperties: false)).ToList(),
            page.Total, query.Skip, query.Take);
    }

    [McpServerTool(Name = "get_log", ReadOnly = true, OpenWorld = false)]
    [Description("Gets one stored log entry by id (from list_logs), with its full exception and all of its properties.")]
    public async Task<McpLogEntry> GetLog(
        [Description("The entry's id (from list_logs).")] long id,
        CancellationToken ct = default)
    {
        await McpToolHelpers.RequirePermissionAsync(_caller, _permissions, LoggingPermissions.View, ct);
        var entry = await _logs.GetAsync(id, ct) ?? throw new McpException($"No log entry found with id {id}.");
        if (_siteContext != null && !IsSystemAdmin
            && (_siteContext.SiteId is not { } site || entry.Entry.SiteId != site))
            throw new McpException($"No log entry found with id {id}.");
        return ToMcp(entry, int.MaxValue, includeProperties: true);
    }

    internal static LogLevel? ParseLevel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (Enum.TryParse<LogLevel>(value.Trim(), ignoreCase: true, out var level)
            && Enum.IsDefined(level) && level != LogLevel.None
            && !int.TryParse(value, out _))
            return level;
        throw new McpException($"Unknown level '{value}'. Use trace, debug, information, warning, error or critical.");
    }

    internal static DateTimeOffset? ParseTime(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (DateTimeOffset.TryParse(value.Trim(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            return parsed;
        throw new McpException($"'{name}' is not a date and time: '{value}'.");
    }

    private static McpLogEntry ToMcp(StoredLogEntry stored, int exceptionLimit, bool includeProperties)
    {
        var e = stored.Entry;
        var truncated = e.Exception is { Length: var length } && length > exceptionLimit;
        return new McpLogEntry(
            stored.Id,
            e.Timestamp,
            e.Level.ToString(),
            e.Message,
            e.MessageTemplate,
            truncated ? e.Exception![..exceptionLimit] : e.Exception,
            truncated,
            e.Category,
            e.RequestPath,
            e.TraceId,
            e.MachineName,
            includeProperties ? e.Properties : null);
    }
}
