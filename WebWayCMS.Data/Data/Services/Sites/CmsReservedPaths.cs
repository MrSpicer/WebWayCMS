namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Paths the culture prefix must never hide and link builders must never prefix: they belong to other pipelines
/// (admin, draft preview, Identity, API, MCP). Matched on a segment boundary, case-insensitively.
/// </summary>
public static class CmsReservedPaths
{
    private static readonly string[] Prefixes = ["/wadmin", "/_preview", "/Identity", "/api", "/mcp"];

    /// <summary>True when <paramref name="path"/> is one of the reserved paths or below one.</summary>
    public static bool IsReserved(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return false;

        foreach (var prefix in Prefixes)
        {
            if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
