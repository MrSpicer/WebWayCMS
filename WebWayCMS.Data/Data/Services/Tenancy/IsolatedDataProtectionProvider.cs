using System.Collections.Concurrent;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>
/// The Data Protection of an isolated host: each tenant's cookies, form tokens and secret settings use the key ring in that
/// tenant's own database, so nothing one tenant's site protects is accepted by another's. The tenant is looked up at each use,
/// because the framework keeps a protector for the life of the host. Work for no served tenant uses the first one's keys.
/// </summary>
public sealed class IsolatedDataProtectionProvider : IDataProtectionProvider
{
    private readonly IReadOnlyList<TenancyOptions.ServedTenant> _served;
    private readonly ITenantContext _current;
    private readonly ITenantDataProtection _rings;

    public IsolatedDataProtectionProvider(IOptions<TenancyOptions> options, ITenantContext current, ITenantDataProtection rings)
    {
        _served = (options ?? throw new ArgumentNullException(nameof(options))).Value.Tenants;
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _rings = rings ?? throw new ArgumentNullException(nameof(rings));
    }

    public IDataProtector CreateProtector(string purpose)
    {
        ArgumentNullException.ThrowIfNull(purpose);
        return new Protector(this, [purpose]);
    }

    private IDataProtector Open(TenancyOptions.ServedTenant tenant, IReadOnlyList<string> purposes)
        // The ring is only opened here, not read: nothing is awaited.
        => _rings.GetAsync(tenant.TenantId, tenant.ConnectionString).GetAwaiter().GetResult().CreateProtector(purposes);

    private TenancyOptions.ServedTenant Current()
    {
        var id = _current.TenantId;
        return _served.FirstOrDefault(t => t.TenantId == id) ?? _served[0];
    }

    private sealed class Protector(IsolatedDataProtectionProvider provider, IReadOnlyList<string> purposes) : IDataProtector
    {
        private readonly ConcurrentDictionary<Guid, IDataProtector> _byTenant = new();

        public IDataProtector CreateProtector(string purpose)
        {
            ArgumentNullException.ThrowIfNull(purpose);
            return new Protector(provider, [.. purposes, purpose]);
        }

        public byte[] Protect(byte[] plaintext) => Inner().Protect(plaintext);

        public byte[] Unprotect(byte[] protectedData) => Inner().Unprotect(protectedData);

        private IDataProtector Inner()
        {
            var tenant = provider.Current();
            return _byTenant.GetOrAdd(tenant.TenantId, _ => provider.Open(tenant, purposes));
        }
    }
}
