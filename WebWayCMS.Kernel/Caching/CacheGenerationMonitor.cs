using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Caching;

/// <summary>
/// Polls the database generation stamps on <see cref="CacheOptions.GenerationPollInterval"/> and advances the local
/// generation past whatever it reads: the catalog's (tenants, sites, settings) and each active tenant's own. In a split
/// deployment (an admin host that writes and rendering-only hosts that share the databases) this is how a render host
/// learns about publishes made elsewhere — within one poll interval. A failing poll is logged and skipped: the cache TTL
/// is the backstop, so a transient database outage must not stop the host from serving. A tenant whose database is slow
/// to answer holds up nobody else: its next poll waits for the running one.
/// </summary>
public class CacheGenerationMonitor : BackgroundService
{
    private readonly ICmsCacheGeneration _generation;
    private readonly ICacheGenerationStore _store;
    private readonly TimeSpan _interval;
    private readonly ISiteRegistry? _sites;
    private readonly ICatalogGenerationStore? _catalog;
    private readonly TenancyOptions _tenancy;
    private readonly Dictionary<Guid, Task> _polls = new();
    private readonly ILogger _logger = Log.ForContext<CacheGenerationMonitor>();

    public CacheGenerationMonitor(
        ICmsCacheGeneration generation,
        ICacheGenerationStore store,
        IOptions<CacheOptions> options,
        ISiteRegistry? sites = null,
        ICatalogGenerationStore? catalog = null,
        IOptions<TenancyOptions>? tenancy = null)
    {
        _generation = generation ?? throw new ArgumentNullException(nameof(generation));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _interval = options?.Value.GenerationPollInterval ?? throw new ArgumentNullException(nameof(options));
        _sites = sites;
        _catalog = catalog;
        _tenancy = tenancy?.Value ?? new TenancyOptions();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_interval <= TimeSpan.Zero)
            return;

        using var timer = CreateTimer(_interval);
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
                if (_catalog != null)
                    _generation.AdvanceCatalog(await _catalog.ReadAsync(stoppingToken));
                // An isolated host has no main database: its tenants' are all there is.
                if (!_tenancy.IsIsolated)
                    _generation.Advance(await _store.ReadAsync(stoppingToken));
                PollTenants(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Cache generation poll failed; the cache TTL is the backstop");
            }
        }
    }

    private void PollTenants(CancellationToken ct)
    {
        if (_sites == null)
            return;
        foreach (var tenant in _sites.ServedTenants(_tenancy).Where(t => t != TenantDefaults.DefaultTenantId))
        {
            if (!_polls.TryGetValue(tenant, out var running) || running.IsCompleted)
                _polls[tenant] = PollTenantAsync(tenant, ct);
        }
    }

    private async Task PollTenantAsync(Guid tenantId, CancellationToken ct)
    {
        // Off this loop's thread, and the override is this call's own.
        await Task.Yield();
        using var tenant = TenantOverrideScope.Use(tenantId);
        try
        {
            var value = await _store.ReadAsync(ct);
            _generation.Advance(_sites!.DefaultTenantId == tenantId ? null : tenantId, value);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Warning(ex, "Cache generation poll of tenant {TenantId} failed; the cache TTL is the backstop", tenantId);
        }
        catch (OperationCanceledException)
        {
            // The host is stopping.
        }
    }

    protected virtual PeriodicTimer CreateTimer(TimeSpan interval) => new(interval);
}
