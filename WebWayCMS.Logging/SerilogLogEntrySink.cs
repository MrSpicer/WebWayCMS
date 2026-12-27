using System.Globalization;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Logging;

/// <summary>
/// The Serilog adapter of database logging, and the only database-logging type that knows Serilog: it maps each
/// <see cref="LogEvent"/> to a framework-neutral <see cref="CmsLogEntry"/> and hands it to
/// <see cref="ILogEntryQueue"/>, which filters, buffers and writes it. Replacing Serilog means writing another
/// adapter that feeds the same queue. Does nothing when database logging is not registered (no queue in DI) and
/// for events logged while the store writes (<see cref="LogWriteScope"/>).
/// </summary>
public sealed class SerilogLogEntrySink : ILogEventSink
{
    internal const string SourceContextProperty = "SourceContext";
    internal const string RequestPathProperty = "RequestPath";
    internal const string TraceIdProperty = "TraceId";

    private readonly ILogEntryQueue? _queue;
    private readonly string _machineName;
    private readonly Func<(Guid? TenantId, Guid? SiteId)>? _ambient;

    public SerilogLogEntrySink(ILogEntryQueue? queue, string machineName, Func<(Guid? TenantId, Guid? SiteId)>? ambient = null)
    {
        _queue = queue;
        _machineName = machineName ?? string.Empty;
        _ambient = ambient;
    }

    /// <summary>A sink over the queue registered in <paramref name="services"/>, if any, for this machine.</summary>
    public static SerilogLogEntrySink FromServices(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var scope = services.GetService<ISiteScope>();
        var registry = services.GetService<ISiteRegistry>();
        var http = services.GetService<IHttpContextAccessor>();
        (Guid? TenantId, Guid? SiteId) Ambient()
        {
            if (scope == null || registry == null)
                return (null, null);
            var site = scope.IsOpen
                ? scope.SiteId
                : http?.HttpContext is { } context ? SiteResolution.Of(context)?.SiteId : null;
            // Work for a tenant as a whole (its retention, say) has no site.
            if (site is not { } siteId)
                return (TenantOverrideScope.TenantId, null);
            return (registry.TenantOfSite(siteId), siteId);
        }
        return new SerilogLogEntrySink(services.GetService<ILogEntryQueue>(), Environment.MachineName, Ambient);
    }

    public void Emit(LogEvent logEvent)
    {
        if (_queue is null || logEvent is null || LogWriteScope.IsActive)
            return;
        var entry = Map(logEvent, _machineName);
        if (_ambient?.Invoke() is { } tags)
            entry = entry with { TenantId = tags.TenantId, SiteId = tags.SiteId };
        _queue.TryEnqueue(entry);
    }

    internal static CmsLogEntry Map(LogEvent logEvent, string machineName)
    {
        var properties = new Dictionary<string, string?>(StringComparer.Ordinal);
        string? category = null, requestPath = null, traceId = logEvent.TraceId?.ToHexString();
        foreach (var (name, value) in logEvent.Properties)
        {
            var text = Text(value);
            switch (name)
            {
                case SourceContextProperty:
                    category = text;
                    break;
                case RequestPathProperty:
                    requestPath = text;
                    break;
                case TraceIdProperty when traceId is null:
                    traceId = text;
                    break;
                default:
                    properties[name] = text;
                    break;
            }
        }

        return new CmsLogEntry(
            logEvent.Timestamp,
            ToLogLevel(logEvent.Level),
            RenderLiteral(logEvent),
            logEvent.MessageTemplate.Text,
            logEvent.Exception?.ToString(),
            category,
            requestPath,
            traceId,
            string.IsNullOrEmpty(machineName) ? null : machineName,
            properties);
    }

    /// <summary>
    /// The rendered message with string values unquoted, as the console's <c>{Message:lj}</c> shows it (Serilog's
    /// default rendering quotes every string, so a message logged through Microsoft.Extensions.Logging, whose
    /// values all arrive as strings, would read <c>'"8080"'</c>).
    /// </summary>
    internal static string RenderLiteral(LogEvent logEvent)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        foreach (var token in logEvent.MessageTemplate.Tokens)
        {
            if (token is PropertyToken property
                && logEvent.Properties.TryGetValue(property.PropertyName, out var value)
                && value is ScalarValue { Value: string text })
            {
                output.Write(text);
                continue;
            }
            token.Render(logEvent.Properties, output, CultureInfo.InvariantCulture);
        }
        return output.ToString();
    }

    internal static LogLevel ToLogLevel(LogEventLevel level) => level switch
    {
        LogEventLevel.Verbose => LogLevel.Trace,
        LogEventLevel.Debug => LogLevel.Debug,
        LogEventLevel.Information => LogLevel.Information,
        LogEventLevel.Warning => LogLevel.Warning,
        LogEventLevel.Error => LogLevel.Error,
        _ => LogLevel.Critical
    };

    private static string? Text(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: null } => null,
        ScalarValue { Value: string s } => s,
        ScalarValue scalar => Convert.ToString(scalar.Value, CultureInfo.InvariantCulture),
        _ => value.ToString(null, CultureInfo.InvariantCulture)
    };
}
