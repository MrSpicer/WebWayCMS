namespace WebWayCMS.Linking;

/// <summary>
/// Builds public links for the current request's variant: a non-default culture's URL carries its prefix
/// (<c>/fr-ca/about</c>), and a list of route rows is reduced to the best culture (the read chain's order).
/// One seam, so the navigation widgets, the article widget, the page head and any host link agree.
/// </summary>
public interface ICmsLinkBuilder
{
    /// <summary>The request's culture tag (<c>""</c> for the site's default culture, whose URLs are bare).</summary>
    string Culture { get; }

    /// <summary>The read chain's cultures, best first (the default last), for choosing a row per route item.</summary>
    IReadOnlyList<string> CultureOrder { get; }

    /// <summary>The link of a bare route pattern in the current culture.</summary>
    string Url(string pattern);

    /// <summary>The link of a bare route pattern in <paramref name="culture"/> (the default culture's URLs are bare).</summary>
    string Url(string pattern, string culture);
}
