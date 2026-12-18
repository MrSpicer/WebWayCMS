using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The free resolver: the request's culture (set by the route transformer from a non-default URL prefix, or by a
/// preview's <c>?culture=</c>) followed by its parent cultures that the site enables, then the default variant. A
/// site that enables no culture, or a bare default-culture request, resolves to the default-only chain, so it behaves
/// exactly as before variants existed. A paid module replaces it (with <c>TryAdd</c>, its resolver wins).
/// </summary>
public sealed class CultureVariantResolver : IContentVariantResolver
{
    private readonly ISiteContext _site;
    private readonly IHttpContextAccessor _http;

    public CultureVariantResolver(ISiteContext site, IHttpContextAccessor http)
    {
        _site = site ?? throw new ArgumentNullException(nameof(site));
        _http = http ?? throw new ArgumentNullException(nameof(http));
    }

    public bool IsCacheable => true;

    public ContentVariantChain Resolve()
    {
        // A bare request (no culture prefix) reads the default chain; this fast path never touches the site's
        // cultures, so the site registry stays lazy for the common default-culture request.
        if (SiteCultures.Normalize(_http.HttpContext?.Items[CmsRequestCulture.ItemKey] as string) is not { } requested)
            return ContentVariantChain.Default;

        var entries = CultureEntries(requested, _site.Cultures);
        return entries.Count == 0 ? ContentVariantChain.Default : new ContentVariantChain(entries);
    }

    /// <summary>
    /// The culture part of a chain for <paramref name="requested"/> (normalized): the requested culture, then its
    /// parent cultures the site enables and makes public (<c>fr-ca</c> → <c>fr</c>), best first, without the default
    /// variant (a chain adds it last). Empty when the site enables no cultures, or when the tag is the default
    /// culture or not enabled. An admin-only culture (not public) never serves as a fallback for another culture;
    /// the requested culture itself stays in its own chain, so the admin and <c>/?culture=</c> previews still read it.
    /// </summary>
    public static List<ContentVariant> CultureEntries(string requested, IReadOnlyList<Sites.SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(cultures);

        // The default culture's variant is "" and its URLs are bare, so it always reads the default chain.
        if (cultures.Count == 0
            || cultures.FirstOrDefault(c => c.IsDefault)?.Culture == requested
            || !cultures.Any(c => !c.IsDefault && c.Culture == requested))
            return [];

        var entries = new List<ContentVariant> { new(requested, string.Empty) };

        // fr-ca falls back to fr when the site enables it publicly, then to the default.
        var parts = requested.Split('-');
        for (var length = parts.Length - 1; length >= 1; length--)
        {
            var parent = string.Join('-', parts.Take(length));
            if (cultures.Any(c => !c.IsDefault && c.IsPublic && c.Culture == parent)
                && !entries.Exists(e => e.Culture == parent))
                entries.Add(new ContentVariant(parent, string.Empty));
        }

        return entries;
    }
}
