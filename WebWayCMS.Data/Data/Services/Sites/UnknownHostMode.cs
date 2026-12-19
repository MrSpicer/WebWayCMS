namespace WebWayCMS.Data.Services.Sites;

/// <summary>What a request for a host name no site has gets.</summary>
public enum UnknownHostMode
{
    /// <summary>The default site.</summary>
    DefaultSite,

    /// <summary>A 404 (health checks still answer).</summary>
    NotFound,
}
