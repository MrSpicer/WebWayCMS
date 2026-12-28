using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Serilog.Core;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Interfaces;
using WebWayCMS.Mcp;
using WebWayCMS.Startup;
using WebWayCMS.Widgets.ViewComponents;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Logging.LoggingModule))]

namespace WebWayCMS.Logging;

/// <summary>The database log: the store, the queue and flush service behind the Serilog sink, the Log Viewer widget and the MCP log tools.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class LoggingModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(LoggingModule).Assembly);
        LoggingPermissions.Declare(cms);
        cms.AddMigrationsContext<LoggingDbContext>(LoggingDbContext.HistoryTable);
        services.TryAddSingleton<TenantLogOutages>();
        // TryAdd, so a host's own store wins.
        services.TryAddScoped<ILogEntryStore, EfLogEntryStore>();
        cms.AddPersonalDataContributor<PersonalData.LoggingPersonalDataContributor>();
        cms.AddPersonalDataContributor<PersonalData.TenantLoggingPersonalDataContributor>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<WebWayCMS.Data.Services.Retention.IDataRetentionRule, Retention.LoggingRetentionRule>());
        CmsLoggingRegistration.ConfigureDatabaseLogging(services, cms.Configuration);
        // UseCmsSerilog (or a host's own ReadFrom.Services) writes to every registered sink.
        services.AddSingleton<ILogEventSink>(SerilogLogEntrySink.FromServices);
        // The Log Viewer widget owns its entry/{logId:long} route.
        services.AddScoped<LogViewerViewComponent>();
        services.AddScoped<IRoutableViewComponent>(sp => sp.GetRequiredService<LogViewerViewComponent>());
        if (cms.HostKind == CmsHostKinds.Admin)
            services.AddMcpToolset<LogToolset>();
    }
}
