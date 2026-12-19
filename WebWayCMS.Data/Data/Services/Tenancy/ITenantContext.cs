namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>The current tenant (derived from the current site, or set explicitly in a background scope).</summary>
public interface ITenantContext
{
    /// <summary>The current tenant's id; null when no tenant exists (before the default is ensured).</summary>
    Guid? TenantId { get; }

    /// <summary>Whether the current tenant is the default one (whose database is the catalog).</summary>
    bool IsDefault { get; }
}
