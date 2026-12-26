namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Mirrors a tenant's catalog rows (sites, host names, cultures, resolved settings, role permission rules) into its database.</summary>
public interface ITenantMirror
{
    /// <summary>Mirrors <paramref name="tenantId"/>; throws when its database can't be written.</summary>
    Task MirrorAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>
    /// Mirrors <paramref name="tenantId"/> after a change the catalog already holds: a failure is logged, never thrown,
    /// and a tenant that is not active is left alone. Provisioning mirrors it in both cases.
    /// </summary>
    Task TryMirrorAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>
    /// Marks a disabled tenant in its own database, so an isolated host stops serving it too; one that is not disabled is
    /// left alone. A failure is logged, never thrown: the periodic run tries again. The mark goes when the tenant is mirrored
    /// as an active one.
    /// </summary>
    Task TryMarkDisabledAsync(Guid tenantId, CancellationToken ct = default);
}
