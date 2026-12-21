namespace WebWayCMS.Startup;

/// <summary>What only a real database can do for a tenant: migrating it, and telling whether it can serve.</summary>
internal interface ITenantDatabase
{
    /// <summary>Creates and migrates the database of <paramref name="tenantId"/>, one host at a time.</summary>
    Task MigrateAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>Why the database of <paramref name="tenantId"/> can't serve (unreachable, not migrated), or null.</summary>
    Task<string?> ProbeAsync(Guid tenantId, CancellationToken ct = default);
}
