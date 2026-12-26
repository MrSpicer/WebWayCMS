using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Retention;

namespace WebWayCMS.Logging.Retention;

/// <summary>The log table keeps entries <c>DataRetention:Logs</c> days (30 by default), then deletes them in batches.</summary>
public sealed class LoggingRetentionRule : IDataRetentionRule
{
    public const int DefaultRetentionDays = 30;

    public string Key => "Logs";

    public int DefaultDays => DefaultRetentionDays;

    public bool PerSite => false;

    /// <summary>Isolated hosts write their log to their tenant's own database.</summary>
    public bool PerTenant => true;

    public async Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        return await services.GetRequiredService<ILogEntryStore>().DeleteBeforeAsync(cutoffUtc, ct);
    }
}
