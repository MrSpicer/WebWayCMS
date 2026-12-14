namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The request culture the route transformer found (a URL prefix, or a preview query value). Both the free
/// culture resolver and the read context read it from <see cref="Microsoft.AspNetCore.Http.HttpContext.Items"/>.
/// A missing value means the site's default culture (the bare URL), whose variant is the default one.
/// </summary>
public static class CmsRequestCulture
{
    /// <summary>The <c>HttpContext.Items</c> key holding the requested (non-default) culture tag.</summary>
    public const string ItemKey = "WebWayCMS:RequestCulture";
}
