namespace WebWayCMS.Data.Services.Sites;

/// <summary>One enabled site culture as listed by <see cref="ISiteService"/> and the registry.</summary>
/// <param name="Culture">The normalized (lowercase) BCP 47 tag.</param>
/// <param name="IsDefault">True for the culture whose variant is the default (<c>""</c>), used with no URL prefix.</param>
/// <param name="Order">The display/fallback order.</param>
public sealed record SiteCultureInfo(string Culture, bool IsDefault, int Order);
