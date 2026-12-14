using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// Turns the admin variant switcher's <c>?culture=…</c>/<c>?segment=…</c> (query or posted form) into the request's
/// write variant, so the edit form, the page/layout zone editor and the history read and write that variant. A bare
/// request (or the default values) keeps the default variant, so a default-only site is unchanged.
/// </summary>
public sealed class ContentVariantScopeFilter : IAsyncActionFilter
{
    /// <summary>The query/form parameter naming the variant culture, matching the shipped culture axis.</summary>
    public const string CultureKey = "culture";

    /// <summary>The query/form parameter naming the variant segment, matching a module's segment axis.</summary>
    public const string SegmentKey = "segment";

    private readonly ISiteContext _site;

    public ContentVariantScopeFilter(ISiteContext site)
    {
        _site = site ?? throw new ArgumentNullException(nameof(site));
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;

        // The draft preview resolves its culture in the route transformer (/_preview?culture=), which also pins the
        // write scope the route transformer's reads use; never overrule it from the raw query here.
        if (http.Request.Path.StartsWithSegments(PreviewConstants.PathPrefix)
            || http.Items.ContainsKey(ContentVariantScope.ItemKey))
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

        var variant = new ContentVariant(normalized, segment?.Trim() ?? string.Empty);
        if (variant == ContentVariant.Default)
        {
            await next();
            return;
        }

        http.Items[ContentVariantScope.ItemKey] = variant;
        await next();
    }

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
