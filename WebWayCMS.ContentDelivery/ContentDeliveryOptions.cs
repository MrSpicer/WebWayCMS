namespace WebWayCMS.ContentDelivery;

/// <summary>Configuration of the delivery API, bound from the "ContentDelivery" section.</summary>
public sealed class ContentDeliveryOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "ContentDelivery";

    /// <summary>The setting's key, which a site may store to turn the API off for itself.</summary>
    public const string EnabledKey = SectionName + ":Enabled";

    /// <summary>
    /// Whether the API answers. Off by default, because turning it on returns the published items of every content type to
    /// anyone, a host's own types included, except those registered with <c>delivered: false</c>.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The origins whose pages may read the API in a browser (e.g. <c>https://www.example.com</c>); <c>*</c> allows every
    /// origin. None by default.
    /// </summary>
    public IList<string> AllowedOrigins { get; set; } = [];

    /// <summary>Whether pages of <paramref name="origin"/> may read the API.</summary>
    public bool Allows(string origin)
        => AllowedOrigins.Any(o => o == "*" || string.Equals(o.TrimEnd('/'), origin, StringComparison.OrdinalIgnoreCase));
}
