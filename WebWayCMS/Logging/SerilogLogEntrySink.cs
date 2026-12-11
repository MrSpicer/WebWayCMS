using System.Globalization;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

using WebWayCMS.Data.Services.Logging;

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

    public SerilogLogEntrySink(ILogEntryQueue? queue, string machineName)
    {
        _queue = queue;
        _machineName = machineName ?? string.Empty;
    }

    /// <summary>A sink over the queue registered in <paramref name="services"/>, if any, for this machine.</summary>
    public static SerilogLogEntrySink FromServices(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return new SerilogLogEntrySink(services.GetService<ILogEntryQueue>(), Environment.MachineName);
    }

    public void Emit(LogEvent logEvent)
    {
        if (_queue is null || logEvent is null || LogWriteScope.IsActive)
            return;
        _queue.TryEnqueue(Map(logEvent, _machineName));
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
