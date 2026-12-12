using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

namespace WebWayCMS.Scheduling;

/// <summary>
/// Runs <see cref="IScheduledPublishingRunner"/> once at start (catching up on what fell due while the host was
/// down) and then every <see cref="ScheduledPublishingOptions.PollInterval"/>. A failing run is logged and skipped:
/// what it did not do is still due at the next one.
/// </summary>
public class ScheduledPublishingService : BackgroundService
{
    private readonly IScheduledPublishingRunner _runner;
    private readonly TimeSpan _interval;
    private readonly ILogger _logger = Log.ForContext<ScheduledPublishingService>();

    public ScheduledPublishingService(IScheduledPublishingRunner runner, IOptions<ScheduledPublishingOptions> options)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _interval = options?.Value.PollInterval ?? throw new ArgumentNullException(nameof(options));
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
                _logger.Warning(ex, "Scheduled publishing run failed; retrying at the next interval");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    /// <summary>False once the host is stopping (or the timer was disposed).</summary>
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
