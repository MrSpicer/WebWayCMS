namespace WebWayCMS.ContentApi;

/// <summary>Configuration of the management API, bound from the "ContentApi" section.</summary>
public sealed class ContentApiOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "ContentApi";

    /// <summary>The setting's key, which a site may store to turn token access off for itself.</summary>
    public const string EnabledKey = SectionName + ":Enabled";

    /// <summary>
    /// Whether API tokens may use the API. Off by default: then only a signed-in admin's browser may, with its cookie.
    /// </summary>
    public bool Enabled { get; set; }
}
