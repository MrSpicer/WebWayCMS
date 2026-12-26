using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Retention;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Retention;

/// <summary>
/// The default <see cref="IDataRetentionRunner"/> (a singleton). One host at a time runs it (the
/// <see cref="IProvisioningLock"/>). Each rule with a limit runs as the system, on its own DI scope: once per site this host
/// serves (in that site's <see cref="ISiteScope"/>), once per tenant, or once with no site. A failing rule, or one site's failure, is
/// logged and skipped; what it did not delete goes at the next run.
/// </summary>
public sealed class DataRetentionRunner : IDataRetentionRunner
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IReadOnlyList<IDataRetentionRule> _rules;
    private readonly DataRetentionOptions _options;
    private readonly ISiteRegistry? _sites;
    private readonly TenancyOptions _tenancy;
    private readonly TimeProvider _time;
    private readonly ILogger _logger = Log.ForContext<DataRetentionRunner>();

    /// <param name="sites">The sites a per-site rule runs in; null: the current one only.</param>
    /// <param name="tenancy">The tenants and sites this host serves; null: all.</param>
    public DataRetentionRunner(
        IServiceScopeFactory scopes, IEnumerable<IDataRetentionRule> rules, IOptions<DataRetentionOptions> options,
        ISiteRegistry? sites = null, TimeProvider? time = null, IOptions<TenancyOptions>? tenancy = null)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _rules = rules?.ToList() ?? throw new ArgumentNullException(nameof(rules));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _sites = sites;
        _tenancy = tenancy?.Value ?? new TenancyOptions();
        _time = time ?? TimeProvider.System;
    }

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var limited = _rules.Where(rule => _options.DaysFor(rule) > 0).ToList();
        if (limited.Count == 0)
            return 0;

        IServiceScope lockScope;
        IAsyncDisposable? held;
        using (new SiteScope().UseNoSite())
        {
            lockScope = _scopes.CreateScope();
            held = lockScope.ServiceProvider.GetService<IProvisioningLock>() is { } provisioning
                ? await provisioning.AcquireAsync(ct)
                : null;
        }
        using var _ = lockScope;
        await using var __ = held;

        var removed = 0;
        foreach (var rule in limited)
        {
            var cutoff = _time.GetUtcNow().UtcDateTime.AddDays(-_options.DaysFor(rule));
            if (rule is { PerSite: false, PerTenant: true })
            {
                foreach (var tenantId in Tenants())
                {
                    using (TenantOverrideScope.Use(tenantId))
                    using (new SiteScope().UseNoSite())
                        removed += await RunAsync(rule, cutoff, null, ct, tenantId);
                }
                continue;
            }
            if (!rule.PerSite)
            {
                using (new SiteScope().UseNoSite())
                    removed += await RunAsync(rule, cutoff, null, ct);
                continue;
            }
            if (_sites == null)
            {
                removed += await RunAsync(rule, cutoff, null, ct);
                continue;
            }
            foreach (var siteId in _sites.ServedSites(_tenancy))
            {
                using (new SiteScope().Use(siteId))
                    removed += await RunAsync(rule, cutoff, siteId, ct);
            }
        }
        return removed;
    }

    /// <summary>The main database, whichever tenants this host serves, then each other tenant it serves.</summary>
    private IEnumerable<Guid> Tenants()
        => new[] { TenantDefaults.DefaultTenantId }.Union(_sites?.ServedTenants(_tenancy) ?? []);

    /// <summary>One rule in the current site, on its own scope, as the system; 0 when it failed (logged).</summary>
    private async Task<int> RunAsync(IDataRetentionRule rule, DateTime cutoff, Guid? siteId, CancellationToken ct, Guid? tenantId = null)
    {
        try
        {
            using var system = SystemActorScope.Begin();
            using var scope = _scopes.CreateScope();
            var removed = await rule.RunAsync(scope.ServiceProvider, cutoff, ct);
            _logger.Information("Data retention {Rule} removed {Count} item(s) older than {Cutoff:u} in site {SiteId}, tenant {TenantId}", rule.Key, removed, cutoff, siteId, tenantId);
            return removed;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.Warning(ex, "Data retention {Rule} failed in site {SiteId}, tenant {TenantId}; it runs again at the next interval", rule.Key, siteId, tenantId);
            return 0;
        }
    }
}
