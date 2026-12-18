namespace WebWayCMS.Services.ContentSeeding;

/// <summary>One culture a seed document's <c>site</c> block enables (see <see cref="ContentSeedSite.Cultures"/>).</summary>
public sealed class ContentSeedCulture
{
    /// <summary>The BCP 47 tag, normalized on sync (<c>en-us</c>, <c>fr-ca</c>).</summary>
    public string? Culture { get; set; }

    /// <summary>True for the site's default culture (its variant is <c>""</c>, used with no URL prefix).</summary>
    public bool Default { get; set; }

    /// <summary>
    /// False for an admin-only language: usable in the admin and <c>/_preview?culture=</c>, but no visitor URLs,
    /// <c>hreflang</c> links or fallbacks. Absent (or true) means public; the default culture is always public.
    /// </summary>
    public bool? Public { get; set; }
}
