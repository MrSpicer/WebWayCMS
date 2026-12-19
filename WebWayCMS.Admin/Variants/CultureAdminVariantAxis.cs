using System.Globalization;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// The free culture axis: the site's enabled cultures, the default one mapping to the bare (default) variant. A site
/// with one culture offers a single option, and the switcher is hidden.
/// </summary>
public sealed class CultureAdminVariantAxis : IContentVariantAxis
{
    private readonly ISiteContext _site;

    public CultureAdminVariantAxis(ISiteContext site)
    {
        _site = site ?? throw new ArgumentNullException(nameof(site));
    }

    public string Name => "culture";

    public string Label => "Language";

    public IReadOnlyList<ContentVariantAxisOption> GetOptions()
        => _site.Cultures
            .OrderBy(c => c.Order)
            .ThenBy(c => c.Culture, StringComparer.Ordinal)
            .Select(c => new ContentVariantAxisOption
            {
                Value = c.IsDefault ? string.Empty : c.Culture,
                Label = LabelFor(c),
            })
            .ToList();

    private static string LabelFor(SiteCultureInfo culture)
    {
        if (culture.IsDefault)
            return $"Default ({DisplayName(culture.Culture)})";

        return DisplayName(culture.Culture);
    }

    private static string DisplayName(string tag)
    {
        try
        {
            return new CultureInfo(tag).DisplayName is { Length: > 0 } name ? name : tag;
        }
        catch (CultureNotFoundException)
        {
            return tag;
        }
    }
}
