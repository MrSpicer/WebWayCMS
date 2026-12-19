using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// Turns the admin variant switcher's <c>?culture=…</c>/<c>?segment=…</c> (query or posted form) into the request's
/// write variant, so the edit form, the page/layout zone editor and the history read and write that variant. Precedence
/// is posted/query culture, then the selected-culture cookie (set by <c>AdminCultureMiddleware</c>), then the site's
/// default; a write variant pinned by the route transformer (the draft preview) is never overruled. A bare request keeps
/// the selected culture, and a default-only site is unchanged. It only acts on admin surfaces (<c>/wadmin</c> and the
/// admin's <c>/api</c>): a public page reads its culture from the URL prefix alone, so <c>/about?culture=fr-ca</c> is
/// the default page, as on a rendering-only host. Screens whose handler is culture-neutral (registries, CMS routes, the
/// single-zone editor) stay in the default variant.
/// </summary>
public sealed class ContentVariantScopeFilter : IAsyncActionFilter
{
    /// <summary>The query/form parameter naming the variant culture, matching the shipped culture axis.</summary>
    public const string CultureKey = "culture";

    /// <summary>The query/form parameter naming the variant segment, matching a module's segment axis.</summary>
    public const string SegmentKey = "segment";

    private readonly ISiteContext _site;
    private readonly IReadOnlyList<IContentVariantAxis> _axes;
    private readonly IContentVariantScope? _scope;
    private readonly IAdminHandlerRegistry? _registry;

    public ContentVariantScopeFilter(
        ISiteContext site,
        IEnumerable<IContentVariantAxis>? axes = null,
        IContentVariantScope? scope = null,
        IAdminHandlerRegistry? registry = null)
    {
        _site = site ?? throw new ArgumentNullException(nameof(site));
        _axes = axes?.ToList() ?? [];
        _scope = scope;
        _registry = registry;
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

        // A screen with no translations ignores the selection: its content is always the default variant.
        if (AdminCultureNeutral.IsNeutralAction(context.ActionDescriptor, context.RouteData.Values, _registry))
        {
            http.Items.Remove(ContentVariantScope.ItemKey);
            http.Items.Remove(ContentVariantScope.PinnedItemKey);
            http.Items.Remove(CmsRequestCulture.ItemKey);
            await next();
            return;
        }

        // A write variant pinned for the whole request by the route transformer (the draft preview) is never overruled.
        if (ContentVariantScope.IsPinned(http))
        {
            await next();
            return;
        }

        var rawCulture = await ReadAsync(http, CultureKey);
        var rawSegment = await ReadAsync(http, SegmentKey);

        // Posted/query culture first, then the cookie selection (recorded by AdminCultureMiddleware), then the default.
        var selectedCulture = rawCulture != null
            ? AdminCultureSelection.ResolveEnabledCulture(rawCulture, _site.Cultures)
            : null;
        selectedCulture ??= AdminCultureSelection.SelectedCultureTag(http, _site.Cultures);
        var variantCulture = AdminCultureSelection.VariantFor(selectedCulture, _site.Cultures).Culture;

        // An invalid or unlisted segment is ignored: the valid culture (or the default) is kept, the segment defaults.
        var normalizedSegment = ContentSegments.Normalize(rawSegment);
        if (normalizedSegment == null || !ContentVariantAxes.IsKnownSegment(normalizedSegment, _axes, _scope))
            normalizedSegment = string.Empty;

        var variant = new ContentVariant(variantCulture, normalizedSegment);
        if (variant == ContentVariant.Default)
        {
            http.Items.Remove(ContentVariantScope.ItemKey);
            http.Items.Remove(CmsRequestCulture.ItemKey);
        }
        else
        {
            http.Items[ContentVariantScope.ItemKey] = variant;

            // Draft reads follow the selected culture with its fallbacks (fr-ca → fr → default), like the culture's
            // visitors: the zone editor shows an untranslated widget from the default language.
            if (variant.Culture.Length > 0)
                http.Items[CmsRequestCulture.ItemKey] = variant.Culture;
            else
                http.Items.Remove(CmsRequestCulture.ItemKey);
        }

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
