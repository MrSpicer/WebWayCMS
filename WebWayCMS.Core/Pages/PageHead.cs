namespace WebWayCMS.Pages;

/// <summary>
/// The <c>&lt;head&gt;</c> tags of one request, built by <see cref="IPageHeadBuilder"/> and emitted by the layout's
/// <c>&lt;cms-page-head&gt;</c> tag helper. Every value is plain text (encoded on output) except
/// <see cref="AdditionalHeadHtml"/> and <see cref="Css"/>, which are already sanitized. An empty value emits no tag.
/// </summary>
public sealed record PageHead
{
    /// <summary>The document title, without the layout's suffix.</summary>
    public string Title { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string Keywords { get; init; } = string.Empty;

    /// <summary>The <c>robots</c> meta content, e.g. <c>noindex, nofollow</c>.</summary>
    public string Robots { get; init; } = string.Empty;

    /// <summary>The absolute canonical URL (also the <c>og:url</c>).</summary>
    public string CanonicalUrl { get; init; } = string.Empty;

    /// <summary>
    /// The <c>rel="alternate" hreflang</c> links (already encoded markup, one per enabled culture plus
    /// <c>x-default</c>); empty off a CMS page, in a preview, or when the site enables no cultures.
    /// </summary>
    public string AlternatesHtml { get; init; } = string.Empty;

    public string OgTitle { get; init; } = string.Empty;

    public string OgDescription { get; init; } = string.Empty;

    /// <summary>The absolute URL of the social image.</summary>
    public string OgImageUrl { get; init; } = string.Empty;

    /// <summary>The image's alt text (<c>og:image:alt</c>).</summary>
    public string OgImageAlt { get; init; } = string.Empty;

    /// <summary><c>og:type</c>: <c>website</c> on a CMS page, else empty.</summary>
    public string OgType { get; init; } = string.Empty;

    /// <summary><c>twitter:card</c>: <c>summary_large_image</c> with an image, <c>summary</c> without, empty off a page.</summary>
    public string TwitterCard { get; init; } = string.Empty;

    /// <summary>The page's sanitized additional <c>&lt;meta&gt;</c>/<c>&lt;link&gt;</c> markup.</summary>
    public string AdditionalHeadHtml { get; init; } = string.Empty;

    /// <summary>The page's sanitized custom CSS (the contents of a <c>&lt;style&gt;</c> element).</summary>
    public string Css { get; init; } = string.Empty;
}
