using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Hosting;
using WebWayCMS.Interfaces;
using WebWayCMS.Linking;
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
    private readonly ICmsLinkBuilder? _links;
    private readonly ISiteContext? _sites;
    private readonly ICMSRouteService? _routes;
    private readonly IReadOnlyList<IRoutableViewComponent> _widgets;
    private readonly IContentZoneService? _zones;
    private readonly ISocialImageSource? _socialImages;

    public PageHeadBuilder(
        IPublicUrlBuilder urls,
        ICmsLinkBuilder? links = null,
        ISiteContext? sites = null,
        ICMSRouteService? routes = null,
        IEnumerable<IRoutableViewComponent>? widgets = null,
        IContentZoneService? zones = null,
        ISocialImageSource? socialImages = null)
    {
        _urls = urls ?? throw new ArgumentNullException(nameof(urls));
        _socialImages = socialImages;
        _links = links;
        _sites = sites;
        _routes = routes;
        _widgets = widgets?.ToList() ?? [];
        _zones = zones;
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
        var alternates = preview ? string.Empty : await AlternatesHtmlAsync(httpContext, page, ct);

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
    /// One <c>hreflang</c> link per enabled public culture, plus <c>x-default</c> for the default culture's URL
    /// (an admin-only culture has no visitor URLs, so it gets none). Every culture gets one even without a
    /// translation: its URL serves the page through the culture's fallback chain, so a
    /// visitor who asked for French stays on the French URL. On the page's own URL each link is the page's route row
    /// in that culture, else the default row behind the culture's prefix. On a widget route (an article under the page)
    /// each link is the widget's route row in that culture filled with the values the widget reported for it
    /// (<see cref="WidgetRouteAlternates"/>, e.g. a translated slug); a widget that reported nothing gets no links.
    /// Empty when the site enables no cultures or the page has no projected route.
    /// </summary>
    private async Task<string> AlternatesHtmlAsync(HttpContext httpContext, PageDTO page, CancellationToken ct)
    {
        if (_links == null || _sites == null || _routes == null)
            return string.Empty;

        var cultures = _sites.Cultures.Where(c => c.IsPublic).ToList();
        if (cultures.Count == 0)
            return string.Empty;

        var pageNodeId = page.Version.Node.Id;
        var alternates = httpContext.Items[CMSRouteTransformer.RouteDataItemKey] is CMSRouteDTO { OwningContentNodeId: { } owner }
                         && owner != pageNodeId
            ? await WidgetAlternatesAsync(httpContext, owner, cultures, ct)
            : await PageAlternatesAsync(pageNodeId, cultures, ct);
        return BuildAlternates(alternates);
    }

    /// <summary>The page's own URL in every enabled culture (see <see cref="AlternatesHtmlAsync"/>).</summary>
    private async Task<List<(string Hreflang, string Href)>> PageAlternatesAsync(
        Guid pageNodeId, IReadOnlyList<SiteCultureInfo> cultures, CancellationToken ct)
    {
        var alternates = new List<(string Hreflang, string Href)>();
        var rows = await _routes!.GetByOwningContentAsync(pageNodeId, ct);
        var defaultRow = rows.FirstOrDefault(r => r.Culture.Length == 0);
        foreach (var culture in cultures)
        {
            var rowCulture = culture.IsDefault ? string.Empty : culture.Culture;
            if ((rows.FirstOrDefault(r => r.Culture == rowCulture) ?? defaultRow) is { } row)
                alternates.Add((culture.Culture, Absolute(_links!.Url(row.Pattern, culture.Culture))));
        }

        if (defaultRow != null)
            alternates.Add(("x-default", Absolute(defaultRow.Pattern)));
        return alternates;
    }

    /// <summary>
    /// A widget route's URL in every enabled culture in which the widget reported route values (directly or through
    /// the culture's fallback chain), filled into the widget's row in that culture, else its default row.
    /// </summary>
    private async Task<List<(string Hreflang, string Href)>> WidgetAlternatesAsync(
        HttpContext httpContext, Guid widgetOwner, IReadOnlyList<SiteCultureInfo> cultures, CancellationToken ct)
    {
        var alternates = new List<(string Hreflang, string Href)>();
        var reported = WidgetRouteAlternates.Get(httpContext)
                       ?? await ResolveLateReportAsync(httpContext, widgetOwner, ct);
        if (reported == null)
            return alternates;

        var rows = await _routes!.GetByOwningContentAsync(widgetOwner, ct);
        var defaultRow = rows.FirstOrDefault(r => r.Culture.Length == 0);
        string? Path(string rowCulture, IEnumerable<string> chain)
        {
            var values = chain.Select(c => reported.GetValueOrDefault(c)).FirstOrDefault(v => v != null);
            var row = rows.FirstOrDefault(r => r.Culture == rowCulture) ?? defaultRow;
            return values == null || row == null ? null : WidgetRouteAlternates.Fill(row.Pattern, values);
        }

        foreach (var culture in cultures)
        {
            var path = culture.IsDefault
                ? Path(string.Empty, [string.Empty])
                : Path(culture.Culture,
                    CultureVariantResolver.CultureEntries(culture.Culture, cultures).Select(e => e.Culture).Append(string.Empty));
            if (path != null)
                alternates.Add((culture.Culture, Absolute(_links!.Url(path, culture.Culture))));
        }

        if (Path(string.Empty, [string.Empty]) is { } xDefault)
            alternates.Add(("x-default", Absolute(xDefault)));
        return alternates;
    }

    /// <summary>
    /// The alternates report when the widget has not rendered yet (it sits in a page layout's zone, whose zones render
    /// after the layout's head): ask the routable widget itself when it is registered, else fall back to the matched
    /// route's current values for the current culture alone — never guess another language's route values.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>?> ResolveLateReportAsync(
        HttpContext httpContext, Guid widgetOwner, CancellationToken ct)
    {
        var routeValues = RouteValues(httpContext);
        if (routeValues.Count == 0)
            return null;

        if (_zones != null)
        {
            var item = await _zones.GetItemByNodeIdAsync(widgetOwner, ct);
            var widget = item == null
                ? null
                : _widgets.FirstOrDefault(w => string.Equals(w.ComponentName, item.ComponentName, StringComparison.OrdinalIgnoreCase));
            if (widget != null && await widget.ResolveRouteAlternatesAsync(widgetOwner, routeValues, ct) is { } resolved)
                return resolved;
        }

        return new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [_links?.Culture ?? string.Empty] = routeValues,
        };
    }

    private static Dictionary<string, string> RouteValues(HttpContext httpContext)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in httpContext.Request.RouteValues)
        {
            if (value != null)
                values[key] = Convert.ToString(value, CultureInfo.InvariantCulture)!;
        }

        return values;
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
        return Absolute(path.HasValue ? path.Value! : "/");
    }

    /// <summary>The public address of a path; the path itself while none is configured, so that a page still renders.</summary>
    private string Absolute(string path)
    {
        try
        {
            return _urls.Absolute(path);
        }
        catch (InvalidOperationException)
        {
            return path;
        }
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
        if (_socialImages == null || nodeId is not Guid id || id == Guid.Empty)
            return null;

        var image = await _socialImages.GetAsync(id, ct);
        return image == null ? null : (Absolute(image.Url), Clean(image.Alt));
    }

    private static string FirstNonEmpty(params string?[] values)
        => values.Select(Clean).FirstOrDefault(v => v.Length > 0) ?? string.Empty;

    private static string Clean(string? value) => value?.Trim() ?? string.Empty;
}
