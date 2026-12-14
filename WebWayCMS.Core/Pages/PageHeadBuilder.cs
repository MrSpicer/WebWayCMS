using System.Text;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Hosting;
using WebWayCMS.Linking;
using WebWayCMS.Models.Image;
using WebWayCMS.Routing;
using WebWayCMS.Security;

namespace WebWayCMS.Pages;

/// <inheritdoc cref="IPageHeadBuilder"/>
/// <remarks>
/// Fallbacks: title = SEO title → the view's title → the page title; social title/description = their own fields →
/// the SEO title/meta description; canonical = the configured absolute http(s) URL → this request's path on the
/// public base URL (<see cref="IPublicUrlBuilder"/>, never the client's <c>Host</c>). A draft or page-history preview
/// gets <c>noindex, nofollow</c> and no canonical/<c>og:url</c>: its URL is not the page's. The additional head
/// markup and the custom CSS are sanitized here (<see cref="HeadMarkupSanitizer"/>), since the layout emits them raw.
/// </remarks>
public sealed class PageHeadBuilder : IPageHeadBuilder
{
    private const string NoIndex = "noindex";
    private const string NoFollow = "nofollow";

    private readonly IPublicUrlBuilder _urls;
    private readonly IImageModel _images;
    private readonly ICmsLinkBuilder? _links;
    private readonly ISiteContext? _sites;
    private readonly ICMSRouteService? _routes;

    public PageHeadBuilder(
        IPublicUrlBuilder urls,
        IImageModel images,
        ICmsLinkBuilder? links = null,
        ISiteContext? sites = null,
        ICMSRouteService? routes = null)
    {
        _urls = urls ?? throw new ArgumentNullException(nameof(urls));
        _images = images ?? throw new ArgumentNullException(nameof(images));
        _links = links;
        _sites = sites;
        _routes = routes;
    }

    /// <inheritdoc/>
    public async Task<PageHead> BuildAsync(HttpContext httpContext, string? viewTitle, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var items = httpContext.Items;
        if (items[CMSRouteTransformer.PageDataItemKey] is not PageDTO page)
            return new PageHead { Title = Clean(viewTitle) };

        var config = items[CMSRouteTransformer.PageConfigItemKey] as PageConfiguration;
        var preview = items[PreviewConstants.DraftRequestItemKey] is true
            || items[PreviewConstants.SnapshotRequestItemKey] != null;

        var title = FirstNonEmpty(config?.SeoTitle, viewTitle, page.Version.Title);
        var description = Clean(config?.MetaDescription);
        var canonical = preview ? string.Empty : CanonicalUrl(httpContext, config?.CanonicalUrl);
        var image = await SocialImageAsync(config?.SocialImageNodeId, ct);
        var alternates = preview ? string.Empty : await AlternatesHtmlAsync(page, ct);

        return new PageHead
        {
            AlternatesHtml = alternates,
            Title = title,
            Description = description,
            Keywords = Clean(config?.Keywords),
            Robots = preview ? $"{NoIndex}, {NoFollow}" : Robots(config),
            CanonicalUrl = canonical,
            OgType = "website",
            OgTitle = FirstNonEmpty(config?.SocialTitle, title),
            OgDescription = FirstNonEmpty(config?.SocialDescription, description),
            OgImageUrl = image?.Url ?? string.Empty,
            OgImageAlt = image?.Alt ?? string.Empty,
            TwitterCard = image == null ? "summary" : "summary_large_image",
            AdditionalHeadHtml = HeadMarkupSanitizer.SanitizeMeta(config?.Meta),
            Css = HeadMarkupSanitizer.SanitizeCss(config?.Style)
        };
    }

    /// <summary>
    /// One <c>hreflang</c> link per enabled culture the page is readable in (its row in that culture, else the default
    /// culture's fallback URL), plus <c>x-default</c> for the default culture's URL. Empty when the site enables no
    /// cultures or the page has no projected route.
    /// </summary>
    private async Task<string> AlternatesHtmlAsync(PageDTO page, CancellationToken ct)
    {
        if (_links == null || _sites == null || _routes == null)
            return string.Empty;

        var cultures = _sites.Cultures;
        if (cultures.Count == 0)
            return string.Empty;

        var rows = await _routes.GetByOwningContentAsync(page.Version.Node.Id, ct);
        if (rows.Count == 0)
            return string.Empty;

        var alternates = new List<(string Hreflang, string Href)>();
        foreach (var culture in cultures)
        {
            var rowCulture = culture.IsDefault ? string.Empty : culture.Culture;
            var row = rows.FirstOrDefault(r => r.Culture == rowCulture)
                      ?? rows.FirstOrDefault(r => r.Culture.Length == 0);
            if (row == null)
                continue;

            alternates.Add((culture.Culture, _urls.Absolute(_links.Url(row.Pattern, culture.Culture))));
        }

        var defaultRow = rows.FirstOrDefault(r => r.Culture.Length == 0);
        if (defaultRow != null)
            alternates.Add(("x-default", _urls.Absolute(defaultRow.Pattern)));

        return BuildAlternates(alternates);
    }

    private static string BuildAlternates(IReadOnlyList<(string Hreflang, string Href)> alternates)
    {
        var encoder = HtmlEncoder.Default;
        var html = new StringBuilder();
        foreach (var (hreflang, href) in alternates)
        {
            html.Append("<link rel=\"alternate\" hreflang=\"")
                .Append(encoder.Encode(hreflang))
                .Append("\" href=\"")
                .Append(encoder.Encode(href))
                .Append("\" />");
        }
        return html.ToString();
    }

    private string CanonicalUrl(HttpContext httpContext, string? configured)
    {
        var url = Clean(configured);
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            return uri.AbsoluteUri;

        var path = httpContext.Request.Path;
        return _urls.Absolute(path.HasValue ? path.Value! : "/");
    }

    private static string Robots(PageConfiguration? config)
    {
        var directives = new List<string>(2);
        if (config?.NoIndex == true)
            directives.Add(NoIndex);
        if (config?.NoFollow == true)
            directives.Add(NoFollow);
        return string.Join(", ", directives);
    }

    private async Task<(string Url, string Alt)?> SocialImageAsync(Guid? nodeId, CancellationToken ct)
    {
        if (nodeId is not Guid id || id == Guid.Empty)
            return null;

        var image = await _images.GetViewModelByNodeIdAsync(id, ct);
        var url = image?.Url;
        return string.IsNullOrEmpty(url) ? null : (_urls.Absolute(url), Clean(image!.AltText));
    }

    private static string FirstNonEmpty(params string?[] values)
        => values.Select(Clean).FirstOrDefault(v => v.Length > 0) ?? string.Empty;

    private static string Clean(string? value) => value?.Trim() ?? string.Empty;
}
