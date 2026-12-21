namespace WebWayCMS.Data.Models;

/// <summary>
/// Whether a tenant can serve: active, its database failed (unavailable), turned off, or its database is still being
/// prepared for the first time. Only an active one does; the unavailable and unfinished ones are tried again.
/// </summary>
public enum TenantState
{
    Active = 0,
    Unavailable = 1,
    Disabled = 2,
    Provisioning = 3
}
