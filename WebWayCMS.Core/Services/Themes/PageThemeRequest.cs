using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Services.Themes;

/// <summary>
/// The per-request marker that a page's theme is known, for views rendered after an action returns (a partial form
/// whose pickers must use the page's theme without changing the admin layout's theme).
/// </summary>
public static class PageThemeRequest
{
    public const string ItemKey = "CMS:PageTheme";

    public static void Set(HttpContext? httpContext, string? theme)
    {
        if (httpContext != null)
            httpContext.Items[ItemKey] = theme;
    }

    public static bool TryGet(HttpContext? httpContext, out string? theme)
    {
        if (httpContext?.Items.TryGetValue(ItemKey, out var value) == true)
        {
            theme = value as string;
            return true;
        }
        theme = null;
        return false;
    }
}
