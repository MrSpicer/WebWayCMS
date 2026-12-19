namespace WebWayCMS;

/// <summary>Tenancy deployment settings from the <c>Tenancy</c> configuration section.</summary>
public sealed class TenancyOptions
{
    public const string SectionName = "Tenancy";

    /// <summary>Catalog mode resolves through the catalog; Isolated needs only tenant databases. Empty/invalid defaults to Catalog.</summary>
    public string Mode { get; set; } = "Catalog";

    /// <summary>Whether this host migrates, syncs, seeds and provisions tenants. False for a render node behind management.</summary>
    public bool Provision { get; set; } = true;

    /// <summary>Tenant and/or site ids this host serves; empty means everything.</summary>
    public List<string> Served { get; set; } = [];

    /// <summary>Tenants with their own connection strings (isolated mode).</summary>
    public List<ServedTenant> Tenants { get; set; } = [];

    public sealed class ServedTenant
    {
        public Guid TenantId { get; set; }
        public string ConnectionString { get; set; } = string.Empty;
        public List<Guid>? Sites { get; set; }
    }
}
