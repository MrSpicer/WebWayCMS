namespace WebWayCMS.Data.Models;

/// <summary>Whether a tenant can serve: active, provisioning or boot failed (unavailable), or turned off.</summary>
public enum TenantState
{
    Active = 0,
    Unavailable = 1,
    Disabled = 2
}
