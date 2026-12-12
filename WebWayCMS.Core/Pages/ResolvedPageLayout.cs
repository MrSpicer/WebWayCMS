namespace WebWayCMS.Pages;

/// <summary>A page layout resolved for a request: its node and the layout file it names.</summary>
/// <param name="NodeId">The page layout's node id (<c>pagelayouts</c>), the owner of its layout zones.</param>
/// <param name="ViewName">The layout file's name, e.g. <c>_Layout</c>.</param>
public sealed record ResolvedPageLayout(Guid NodeId, string ViewName)
{
    /// <summary>The <c>HttpContext.Items</c> key of the page layout a page controller resolved for the request.</summary>
    public const string ItemKey = "CMS:PageLayout";

    /// <summary>The application-relative path MVC renders the layout from: <c>/Views/Shared/{ViewName}.cshtml</c>.</summary>
    public string ViewPath => PathFor(ViewName);

    /// <summary>The path of the layout file named <paramref name="viewName"/>.</summary>
    public static string PathFor(string viewName) => $"/Views/Shared/{viewName}.cshtml";

    /// <summary>
    /// The layout file name in a view path (<c>/Views/Shared/_Layout.cshtml</c> → <c>_Layout</c>), or null when the
    /// path is empty.
    /// </summary>
    public static string? NameOf(string? viewPath)
        => string.IsNullOrWhiteSpace(viewPath) ? null : Path.GetFileNameWithoutExtension(viewPath.Replace('\\', '/'));
}
