using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// Turns the admin variant switcher's <c>?culture=…</c>/<c>?segment=…</c> (query or posted form) into the request's
/// write variant, so the edit form, the page/layout zone editor and the history read and write that variant. A bare
/// request (or the default values) keeps the default variant, so a default-only site is unchanged. It only acts on
/// admin surfaces (<c>/wadmin</c> and the admin's <c>/api</c>): a public page reads its culture from the URL prefix
/// alone, so <c>/about?culture=fr-ca</c> is the default page, as on a rendering-only host.
/// </summary>
public sealed class ContentVariantScopeFilter : IAsyncActionFilter
{
    /// <summary>The query/form parameter naming the variant culture, matching the shipped culture axis.</summary>
    public const string CultureKey = "culture";

    /// <summary>The query/form parameter naming the variant segment, matching a module's segment axis.</summary>
    public const string SegmentKey = "segment";

    private readonly ISiteContext _site;
    private readonly IReadOnlyList<IAdminVariantAxis> _axes;

    public ContentVariantScopeFilter(ISiteContext site, IEnumerable<IAdminVariantAxis>? axes = null)
    {
        _site = site ?? throw new ArgumentNullException(nameof(site));
        _axes = axes?.ToList() ?? [];
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;

        // Public pages (registered as MVC controllers too) and the draft preview (/_preview?culture=, resolved by the
        // route transformer) never take a variant from here: only the URL prefix or the transformer chooses theirs.
        if (!IsAdminSurface(http.Request.Path))
        {
            await next();
            return;
        }

        // A write variant something earlier pinned for the whole request is never overruled from the raw query here.
        if (http.Items.ContainsKey(ContentVariantScope.ItemKey))
        {
            await next();
            return;
        }

        var culture = await ReadAsync(http, CultureKey);
        var segment = await ReadAsync(http, SegmentKey);
        if (culture == null && segment == null)
        {
            await next();
            return;
        }

        var normalized = string.IsNullOrWhiteSpace(culture) ? string.Empty : SiteCultures.Normalize(culture);
        if (normalized == null)
        {
            // An unparseable culture leaves the default variant: the form still loads, and nothing is written by accident.
            await next();
            return;
        }

        // The default culture's own tag is the bare variant, and a tag the site has not enabled is refused: either
        // would otherwise mint a version the site never reads.
        normalized = SiteCultures.ResolveVariantCulture(normalized, _site.Cultures);
        if (normalized == null)
        {
            await next();
            return;
        }

        var normalizedSegment = ContentSegments.Normalize(segment);
        if (normalizedSegment == null || !AdminVariantAxes.IsKnownSegment(normalizedSegment, _axes))
        {
            await next();
            return;
        }

        var variant = new ContentVariant(normalized, normalizedSegment);
        if (variant == ContentVariant.Default)
        {
            await next();
            return;
        }

        http.Items[ContentVariantScope.ItemKey] = variant;

        // Draft reads follow the selected culture with its fallbacks (fr-ca → fr → default), like the culture's
        // visitors: the zone editor shows an untranslated widget from the default language.
        if (variant.Culture.Length > 0 && !http.Items.ContainsKey(CmsRequestCulture.ItemKey))
            http.Items[CmsRequestCulture.ItemKey] = variant.Culture;
        await next();
    }

    /// <summary>The admin pages and the admin's JSON API (the zone editor's widget calls, media upload).</summary>
    internal static bool IsAdminSurface(PathString path)
        => AdminPathPrefix.Matches(path.Value ?? string.Empty)
            || path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);

    private static async Task<string?> ReadAsync(HttpContext http, string key)
    {
        if (http.Request.Query.TryGetValue(key, out var values) && !StringValues.IsNullOrEmpty(values))
            return values.ToString();

        if (!http.Request.HasFormContentType)
            return null;

        var form = await http.Request.ReadFormAsync(http.RequestAborted);
        return form.TryGetValue(key, out var posted) && !StringValues.IsNullOrEmpty(posted) ? posted.ToString() : null;
    }
}
