using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>
/// Whether this host can serve. Not while the main database can't be reached or isn't migrated yet (another host may be
/// preparing it). A tenant's own database that fails only degrades the host, which still answers for the others; an
/// isolated host, which has nothing else, is unhealthy when none of its tenants can be served.
/// </summary>
internal sealed class CmsDatabaseHealthCheck : IHealthCheck
{
    /// <summary>How long one database may take to answer.</summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    private readonly ITenantDatabase _databases;
    private readonly ISiteRegistry _sites;
    private readonly ITenantSecretPolicy _secrets;
    private readonly TenancyOptions _tenancy;

    public CmsDatabaseHealthCheck(
        ITenantDatabase databases, ISiteRegistry sites, ITenantSecretPolicy secrets, IOptions<TenancyOptions> tenancy)
    {
        _databases = databases ?? throw new ArgumentNullException(nameof(databases));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _tenancy = (tenancy ?? throw new ArgumentNullException(nameof(tenancy))).Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (_tenancy.IsIsolated)
        {
            var served = _tenancy.Tenants.Select(t => t.TenantId).ToList();
            var down = await ProbeAsync(served, cancellationToken);
            return down.Count == served.Count
                ? HealthCheckResult.Unhealthy("No tenant's database can be served.", data: down)
                : Result(down);
        }

        if (await ProbeAsync(TenantDefaults.DefaultTenantId, cancellationToken) is { } problem)
            return HealthCheckResult.Unhealthy(problem);

        var tenants = _sites.ServedTenants(_tenancy).Where(t => t != TenantDefaults.DefaultTenantId).ToList();
        if (tenants.Count > 0 && _secrets.Refusal is { } refusal)
            return HealthCheckResult.Unhealthy(refusal);
        return Result(await ProbeAsync(tenants, cancellationToken));
    }

    private static HealthCheckResult Result(IReadOnlyDictionary<string, object> down)
        => down.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded($"{down.Count} tenant database(s) can't be served.", data: down);

    /// <summary>The problem of each tenant that has one, by its id.</summary>
    private async Task<IReadOnlyDictionary<string, object>> ProbeAsync(IReadOnlyList<Guid> tenants, CancellationToken ct)
    {
        var problems = await Task.WhenAll(tenants.Select(t => ProbeAsync(t, ct)));
        return tenants.Zip(problems).Where(p => p.Second != null).ToDictionary(p => p.First.ToString(), p => (object)p.Second!);
    }

    private async Task<string?> ProbeAsync(Guid tenant, CancellationToken ct)
    {
        try
        {
            return await _databases.ProbeAsync(tenant, ct).WaitAsync(ProbeTimeout, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return ex.Message;
        }
    }
}
