namespace WebWayCMS.Data.Models;

/// <summary>Where a permission rule applies: everywhere, on every site of a tenant, or on one site.</summary>
public enum PermissionRuleScope
{
    System = 0,
    Tenant = 1,
    Site = 2
}
