namespace WebWayCMS;

/// <summary>Tenancy deployment settings from the <c>Tenancy</c> configuration section.</summary>
public sealed class TenancyOptions
{
    public const string SectionName = "Tenancy";

    /// <summary>The default of <see cref="MaxPoolSize"/>.</summary>
    public const int DefaultMaxPoolSize = 20;

    /// <summary>Catalog mode resolves through the catalog; Isolated needs only tenant databases. Empty/invalid defaults to Catalog.</summary>
    public string Mode { get; set; } = "Catalog";

    /// <summary>
    /// Whether this host migrates, syncs, seeds and provisions databases. False for a render node behind a management
    /// host; an isolated host never does, whatever this says (<see cref="PreparesDatabases"/>).
    /// </summary>
    public bool Provision { get; set; } = true;

    /// <summary>
    /// The most connections this host opens to one tenant's own database, unless its connection string sets
    /// <c>Maximum Pool Size</c> itself. The main connection string is used as it is.
    /// </summary>
    public int MaxPoolSize { get; set; } = DefaultMaxPoolSize;

    /// <summary>
    /// How often a host that prepares databases copies the catalog to the tenant databases again and retries the tenants
    /// that are unavailable or whose creation was interrupted. Zero turns it off.
    /// </summary>
    public TimeSpan ReconcileInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Tenant and/or site ids this host serves; empty means everything.</summary>
    public List<string> Served { get; set; } = [];

    /// <summary>Tenants with their own connection strings (isolated mode).</summary>
    public List<ServedTenant> Tenants { get; set; } = [];

    /// <summary>Whether this host reads its tenants' databases only and has no catalog.</summary>
    public bool IsIsolated => string.Equals(Mode, "Isolated", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether this host migrates, syncs, seeds and provisions.</summary>
    public bool PreparesDatabases => Provision && !IsIsolated;

    /// <summary>What is wrong with the section, or null.</summary>
    public string? Validate()
    {
        if (MaxPoolSize < 1)
            return $"'{SectionName}:MaxPoolSize' must be at least 1.";
        if (ReconcileInterval < TimeSpan.Zero)
            return $"'{SectionName}:ReconcileInterval' must not be negative.";
        if (!IsIsolated)
            return null;
        if (Tenants.Count == 0 || Tenants.Any(t => t.TenantId == Guid.Empty || string.IsNullOrWhiteSpace(t.ConnectionString)))
            return $"'{SectionName}:Mode' is Isolated, so '{SectionName}:Tenants' must list each served tenant with its TenantId and ConnectionString.";
        return Tenants.DistinctBy(t => t.TenantId).Count() == Tenants.Count
            ? null
            : $"'{SectionName}:Tenants' lists a tenant twice.";
    }

    public sealed class ServedTenant
    {
        public Guid TenantId { get; set; }
        public string ConnectionString { get; set; } = string.Empty;
        public List<Guid>? Sites { get; set; }
    }
}
