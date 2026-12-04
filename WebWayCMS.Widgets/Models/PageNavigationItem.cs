namespace WebWayCMS.Widgets.Models;

public sealed class PageNavigationItem
{
    public string Title { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public bool IsPublished { get; init; }
    public List<PageNavigationItem> Children { get; init; } = new();
}