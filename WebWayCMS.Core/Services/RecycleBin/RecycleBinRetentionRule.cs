using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Services.Retention;

namespace WebWayCMS.Services.RecycleBin;

/// <summary>The recycle bin keeps an entry <c>DataRetention:RecycleBin</c> days (30 by default), then deletes it for good.</summary>
public sealed class RecycleBinRetentionRule : IDataRetentionRule
{
    public const int DefaultRetentionDays = 30;

    public string Key => "RecycleBin";

    public int DefaultDays => DefaultRetentionDays;

    public bool PerSite => true;

    public async Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        return (await services.GetRequiredService<IRecycleBinService>().EmptyAsync(cutoffUtc, ct)).Purged;
    }
}
