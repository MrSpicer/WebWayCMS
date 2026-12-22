using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services.Retention;

namespace WebWayCMS.Retention;

/// <summary>
/// Runs <see cref="IDataRetentionRunner"/> at start and then every <see cref="DataRetentionOptions.Interval"/>, on the admin
/// host only. A failing run is logged and skipped.
/// </summary>
public class DataRetentionService : BackgroundService
{
    private readonly IDataRetentionRunner _runner;
    private readonly TimeSpan _interval;
    private readonly ILogger _logger = Log.ForContext<DataRetentionService>();

    public DataRetentionService(IDataRetentionRunner runner, IOptions<DataRetentionOptions> options)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _interval = options?.Value.Interval ?? throw new ArgumentNullException(nameof(options));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = CreateTimer(_interval);
        do
        {
            try
            {
                await _runner.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Data retention run failed; retrying at the next interval");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    /// <summary>False once the host is stopping.</summary>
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
