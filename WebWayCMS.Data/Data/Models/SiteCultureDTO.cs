namespace WebWayCMS.Data.Models;

/// <summary>
/// A language enabled on a <see cref="SiteDTO"/>: a BCP 47 tag (lowercase), one of which is the site's default.
/// The default culture maps to the <see cref="Services.Variants.ContentVariant.Default"/> variant (<c>""</c>); every
/// other enabled culture is a URL prefix and the first entry of its variant chain. This is site configuration, not
/// content.
/// </summary>
public record SiteCultureDTO
{
    /// <summary>The longest culture tag stored (BCP 47, e.g. <c>fr-ca</c>).</summary>
    public const int CultureMaxLength = 32;

    public Guid Id { get; set; }

    public Guid SiteId { get; set; }

    /// <summary>The normalized (lowercase) BCP 47 tag.</summary>
    public string Culture { get; set; } = string.Empty;

    /// <summary>True for the one culture whose variant is the default (<c>""</c>).</summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// False for an admin-only language: usable in the admin and <c>/_preview?culture=</c>, but its URL prefix is
    /// never stripped (so a prefixed request is a 404), it gets no <c>hreflang</c> links and it never serves as a
    /// fallback for another public culture. The default culture is always public.
    /// </summary>
    public bool IsPublic { get; set; } = true;

    /// <summary>The display/fallback order (the default is normally first).</summary>
    public int Order { get; set; }
}
