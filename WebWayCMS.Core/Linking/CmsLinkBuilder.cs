using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Linking;

/// <inheritdoc cref="ICmsLinkBuilder"/>
public sealed class CmsLinkBuilder : ICmsLinkBuilder
{
    private readonly IContentReadContext _readContext;
    private readonly ISiteContext _sites;

    public CmsLinkBuilder(IContentReadContext readContext, ISiteContext sites)
    {
        _readContext = readContext ?? throw new ArgumentNullException(nameof(readContext));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
    }

    public string Culture => _readContext.Variants.Entries[0].Culture;

    public IReadOnlyList<string> CultureOrder
        => _readContext.Variants.Entries.Select(e => e.Culture).Distinct(StringComparer.Ordinal).ToList();

    public string Url(string pattern) => Url(pattern, Culture);

    public string Url(string pattern, string culture)
    {
        var normalized = RoutePatternRules.Normalize(pattern);
        var tag = SiteCultures.Normalize(culture);
        if (tag == null || !HasPrefix(tag) || CmsReservedPaths.IsReserved(normalized))
            return normalized;

        return normalized == "/" ? "/" + tag : "/" + tag + normalized;
    }

    /// <summary>
    /// Whether URLs of <paramref name="culture"/> carry its prefix: not the default culture (bare URLs) and not an
    /// admin-only culture (the transformer never strips its prefix, so its pages answer only at the bare URL).
    /// </summary>
    private bool HasPrefix(string culture)
    {
        var match = _sites.Cultures.FirstOrDefault(c => c.Culture == culture);
        return match is not ({ IsDefault: true } or { IsPublic: false });
    }
}
