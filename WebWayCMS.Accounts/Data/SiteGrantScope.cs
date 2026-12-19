namespace WebWayCMS.Data.Models;

/// <summary>What a grant's role applies to: the whole installation (system), every site of one tenant, or one site.</summary>
public enum SiteGrantScope
{
    System = 0,
    Tenant = 1,
    Site = 2
}
