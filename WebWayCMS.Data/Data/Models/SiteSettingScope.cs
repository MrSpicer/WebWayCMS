namespace WebWayCMS.Data.Models;

/// <summary>Whether a setting applies to a tenant (all its sites) or one site.</summary>
public enum SiteSettingScope
{
    Tenant = 0,
    Site = 1
}
