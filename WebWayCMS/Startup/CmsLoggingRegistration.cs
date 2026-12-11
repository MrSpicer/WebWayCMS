using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Logging;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsLoggingRegistration
{
    /// <summary>
    /// Registers database logging in both deployment modes (they share the database, so a rendering-only host's
    /// warnings land in the same table). The queue and the flush service are registered only when
    /// <see cref="DatabaseLoggingOptions.Enabled"/>; the <see cref="ILogEntryStore"/> they write to (and the admin
    /// viewer and MCP read from) is registered with the rendering core types, so it is there either way. A
    /// logging-framework adapter (<see cref="SerilogLogEntrySink"/>) finds the queue in DI. An invalid section fails
    /// startup (<c>ValidateOnStart</c>).
    /// </summary>
    internal static void ConfigureDatabaseLogging(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(DatabaseLoggingOptions.SectionName);
        services.AddOptions<DatabaseLoggingOptions>()
            .Bind(section)
            .Validate(o => o.IsValid(),
                $"'{DatabaseLoggingOptions.SectionName}' is invalid: MinimumLevel must be a level (not None), BatchSize "
                + $"1–{DatabaseLoggingOptions.MaxBatchSize}, QueueLimit 1–{DatabaseLoggingOptions.MaxQueueLimit}, "
                + $"FlushInterval {DatabaseLoggingOptions.MinFlushInterval}–{DatabaseLoggingOptions.MaxFlushInterval}.")
            .ValidateOnStart();

        if (!(section.Get<DatabaseLoggingOptions>()?.Enabled ?? true))
            return;

        services.AddSingleton<LogEntryQueue>();
        services.AddSingleton<ILogEntryQueue>(sp => sp.GetRequiredService<LogEntryQueue>());
        services.AddHostedService<LogEntryFlushService>();
    }
}
