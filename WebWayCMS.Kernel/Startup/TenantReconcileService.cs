using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>
/// Runs <see cref="ITenantProvisioner.ReconcileAsync"/> every <see cref="TenancyOptions.ReconcileInterval"/>, on the hosts
/// that prepare databases. The first run is one interval after the start, which has just provisioned every tenant.
/// </summary>
internal sealed class TenantReconcileService : BackgroundService
{
    private readonly ITenantProvisioner _tenants;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _time;
    private readonly ILogger _logger = Log.ForContext<TenantReconcileService>();

    public TenantReconcileService(ITenantProvisioner tenants, IOptions<TenancyOptions> options, TimeProvider? time = null)
    {
        _tenants = tenants ?? throw new ArgumentNullException(nameof(tenants));
        _interval = (options ?? throw new ArgumentNullException(nameof(options))).Value.ReconcileInterval;
        _time = time ?? TimeProvider.System;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_interval <= TimeSpan.Zero)
            return;

        try
        {
            while (true)
            {
                await Task.Delay(_interval, _time, stoppingToken);
                await RunOnceAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            await _tenants.ReconcileAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Warning(ex, "The periodic run over the tenants failed; retrying at the next interval.");
        }
    }
}
