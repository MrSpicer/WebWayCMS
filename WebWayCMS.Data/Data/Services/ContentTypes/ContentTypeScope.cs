namespace WebWayCMS.Data.Services.ContentTypes;

/// <summary>Which scope a content type's nodes live in: one site, or the whole tenant (shared by every site).</summary>
public enum ContentTypeScope
{
    /// <summary>Nodes belong to one site and are visible only there.</summary>
    Site = 0,

    /// <summary>Nodes have no site (<see cref="Models.ContentNode.SiteId"/> is null) and are visible from every site of the tenant.</summary>
    Tenant = 1
}
