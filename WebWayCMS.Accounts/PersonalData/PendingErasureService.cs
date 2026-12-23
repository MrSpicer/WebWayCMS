using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Serilog;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Accounts.PersonalData;

/// <summary>
/// Retries pending personal data erasures (a tenant database was unreachable) at start and every interval. Each pass
/// runs with no site on a scope of its own; a failing pass is logged and skipped.
/// </summary>
public class PendingErasureService : BackgroundService
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger _logger = Log.ForContext<PendingErasureService>();

    public PendingErasureService(IServiceScopeFactory scopes)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = CreateTimer(DefaultInterval);
        do
        {
            try
            {
                await RetryOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Retrying pending personal data erasures failed; retrying at the next interval");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    /// <summary>One pass over the pending erasures; returns how many finished.</summary>
    public async Task<int> RetryOnceAsync(CancellationToken ct = default)
    {
        using var site = new SiteScope().UseNoSite();
        using var scope = _scopes.CreateScope();
        var service = scope.ServiceProvider.GetService<IPersonalDataService>();
        return service == null ? 0 : await service.RetryPendingAsync(ct);
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    protected virtual PeriodicTimer CreateTimer(TimeSpan interval) => new(interval);
}
