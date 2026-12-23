namespace WebWayCMS.Services.Themes;

/// <summary>Which side of a site's theming a path belongs to.</summary>
public static class ThemeSelectionPaths
{
    public static bool IsAdminSide(string? path)
    {
        path ??= string.Empty;
        return path.Equals("/wadmin", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/wadmin/", StringComparison.OrdinalIgnoreCase)
               || path.Equals("/api", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
    }
}
