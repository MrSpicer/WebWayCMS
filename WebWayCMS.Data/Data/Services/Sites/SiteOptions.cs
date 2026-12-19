namespace WebWayCMS.Data.Services.Sites;

/// <summary>Site resolution settings (configuration section <c>Sites</c>).</summary>
public sealed class SiteOptions
{
    public const string SectionName = "Sites";

    /// <summary>What a request for a host name no site has gets; the default site unless set.</summary>
    public UnknownHostMode UnknownHost { get; set; } = UnknownHostMode.DefaultSite;
}
