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
        if (tag == null || IsDefaultCulture(tag) || CmsReservedPaths.IsReserved(normalized))
            return normalized;

        return normalized == "/" ? "/" + tag : "/" + tag + normalized;
    }

    private bool IsDefaultCulture(string culture)
        => _sites.Cultures.FirstOrDefault(c => c.IsDefault)?.Culture == culture;
}
