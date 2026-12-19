using Microsoft.Extensions.Logging;

namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// One log event in the CMS's own shape, independent of the logging framework that produced it and of the store
/// that keeps it. A logging-framework adapter (today the Serilog sink) builds it and hands it to
/// <see cref="ILogEntryQueue"/>; an <see cref="ILogEntryStore"/> persists it.
/// </summary>
/// <param name="Timestamp">When the event happened.</param>
/// <param name="Level">The event's level, on the .NET logging abstraction's scale.</param>
/// <param name="Message">The rendered message.</param>
/// <param name="MessageTemplate">The message template, when the framework has one.</param>
/// <param name="Exception">The exception's full text (<see cref="System.Exception.ToString"/>), if any.</param>
/// <param name="Category">The logger category (source context), if any.</param>
/// <param name="RequestPath">The request path the event was logged under, if any.</param>
/// <param name="TraceId">The request/trace id, if any.</param>
/// <param name="MachineName">The host that logged it (tells the admin host from a rendering-only host).</param>
/// <param name="Properties">The event's remaining properties, as strings.</param>
public sealed record CmsLogEntry(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Message,
    string? MessageTemplate,
    string? Exception,
    string? Category,
    string? RequestPath,
    string? TraceId,
    string? MachineName,
    IReadOnlyDictionary<string, string?> Properties)
{
    /// <summary>The tenant of the request or scope that logged the entry; null for host-level entries.</summary>
    public Guid? TenantId { get; init; }

    /// <summary>The site of the request or scope that logged the entry; null for host-level entries.</summary>
    public Guid? SiteId { get; init; }
}
