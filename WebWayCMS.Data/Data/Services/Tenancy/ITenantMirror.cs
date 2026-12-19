namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Mirrors a tenant's catalog rows (sites, host names, cultures, resolved settings) into its database.</summary>
public interface ITenantMirror
{
    Task MirrorAsync(Guid tenantId, CancellationToken ct = default);
}
