namespace WebWayCMS.Mcp;

/// <summary>One installed theme, as reported by <c>list_themes</c>.</summary>
public sealed record McpThemeInfo(
    string Name,
    string Title,
    IReadOnlyList<string> Supports,
    IReadOnlyList<McpThemeSite> Sites);
