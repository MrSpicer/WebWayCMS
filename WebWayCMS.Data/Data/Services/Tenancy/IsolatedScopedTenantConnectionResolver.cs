using Microsoft.Extensions.Options;

namespace WebWayCMS.Data.Services.Tenancy;

/// <inheritdoc cref="IScopedTenantConnectionResolver"/> for an isolated stack: connections come from Tenancy:Served.
public sealed class IsolatedScopedTenantConnectionResolver : IScopedTenantConnectionResolver
{
    private readonly string _main;
    private readonly Dictionary<Guid, string> _served;

    public IsolatedScopedTenantConnectionResolver(ITenantConnectionResolver main, IOptions<WebWayCMS.TenancyOptions>? tenancy = null)
    {
        _main = main?.MainConnectionString ?? throw new ArgumentNullException(nameof(main));
        _served = (tenancy?.Value.Tenants ?? []).Where(t => t.ConnectionString.Length > 0)
            .GroupBy(t => t.TenantId).ToDictionary(g => g.Key, g => g.First().ConnectionString);
    }

    public string Resolve(Guid? tenantId)
        => tenantId is { } id && _served.TryGetValue(id, out var connection) ? connection : _main;
}
