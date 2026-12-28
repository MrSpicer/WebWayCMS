using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Editing;

/// <summary>
/// Removes expired editor presence and change rows older than the retention every
/// <see cref="EditingAwarenessOptions.PruneInterval"/>, each pass on a scope of its own. Presence is kept for
/// <see cref="PresenceGraceMultiplier"/> times the expiry (an expired row is ignored on read anyway). A failing pass
/// is logged and skipped: the rows are only advisory, and the next pass catches up.
/// </summary>
public class EditingAwarenessPruneService : BackgroundService
{
    /// <summary>How many presence expiries an expired row is kept before it is removed.</summary>
    public const int PresenceGraceMultiplier = 10;

    private readonly IServiceScopeFactory _scopes;
    private readonly EditingAwarenessOptions _options;
    private readonly TimeProvider _time;
    private readonly ISiteRegistry? _sites;
    private readonly TenancyOptions _tenancy;
    private readonly ILogger _logger = Log.ForContext<EditingAwarenessPruneService>();

    public EditingAwarenessPruneService(
        IServiceScopeFactory scopes,
        IOptions<EditingAwarenessOptions> options,
        TimeProvider? time = null,
        ISiteRegistry? sites = null,
        IOptions<TenancyOptions>? tenancy = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _time = time ?? TimeProvider.System;
        _sites = sites;
        _tenancy = tenancy?.Value ?? new TenancyOptions();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = CreateTimer(_options.PruneInterval);
        while (true)
        {
            bool ticked;
            try
            {
                ticked = await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // The timer was disposed (the only way WaitForNextTickAsync returns false).
            if (!ticked)
                return;

            try
            {
                await PruneOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Pruning editor presence and content activity failed; the next pass retries");
            }
        }
    }

    /// <summary>
    /// One pass: removes presence past its grace and change rows past the retention. Both tables hold every site's
    /// rows and expire by age alone, so one site-less pass covers all sites of a tenant; each served tenant's database gets one.
    /// </summary>
    public async Task PruneOnceAsync(CancellationToken ct = default)
    {
        if (_sites == null)
        {
            await PruneDatabaseAsync(ct);
            return;
        }

        var failures = new List<Exception>();
        foreach (var tenantId in _sites.TenantsToRun(_tenancy))
        {
            using var tenant = TenantOverrideScope.Use(tenantId);
            try
            {
                await PruneDatabaseAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failures.Add(ex);
            }
        }
        if (failures.Count > 0)
            throw new AggregateException("Pruning failed for a tenant.", failures);
    }

    private async Task PruneDatabaseAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        using var site = new SiteScope().UseNoSite();
        using var scope = _scopes.CreateScope();
        var presence = scope.ServiceProvider.GetRequiredService<IEditorPresenceStore>();
        var activity = scope.ServiceProvider.GetRequiredService<IContentActivityStore>();
        await presence.PruneAsync(now - _options.PresenceExpiry * PresenceGraceMultiplier, ct);
        await activity.PruneAsync(now - _options.ActivityRetention, ct);
    }

    protected virtual PeriodicTimer CreateTimer(TimeSpan interval) => new(interval);
}
