namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Well-known values the catalog, the kernel migration and boot share.</summary>
public static class TenantDefaults
{
    /// <summary>The default tenant's id. It is stable so the catalog migration and the kernel backfill agree.</summary>
    public static readonly Guid DefaultTenantId = Guid.Parse("10000000-0000-4000-8000-000000000001");
}
