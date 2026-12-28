using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.ContentDelivery;

/// <summary>The site's public languages, as the API names them.</summary>
internal static class SiteContextExtensions
{
    /// <summary>The culture of the default variant; empty on a site with one language.</summary>
    public static string DefaultCulture(this ISiteContext site)
        => site.Cultures.FirstOrDefault(c => c.IsDefault)?.Culture ?? string.Empty;

    /// <summary>
    /// The variant culture (empty for the default) of the language <paramref name="requested"/>, or null for one the site does not
    /// have or keeps to its admin.
    /// </summary>
    public static string? PublicCulture(this ISiteContext site, string requested)
        => SiteCultures.Normalize(requested) is { } culture
            ? SiteCultures.ResolveVariantCulture(culture, site.Cultures.Where(c => c.IsPublic || c.IsDefault).ToList())
            : null;
}
