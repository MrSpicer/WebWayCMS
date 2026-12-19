namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>Scoped wrapper that resolves synchronously for DbContext options (safe for per-scope connections).</summary>
public interface IScopedTenantConnectionResolver
{
    string Resolve(Guid? tenantId);
}
