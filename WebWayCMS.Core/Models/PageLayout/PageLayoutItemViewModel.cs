namespace WebWayCMS.Models.PageLayout;

/// <summary>A row of the Page Layouts admin list.</summary>
public sealed class PageLayoutItemViewModel
{
    public Guid NodeId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ViewName { get; init; } = string.Empty;
    public bool IsPublished { get; init; }

    /// <summary>Live, with drafts (its fields or its zones) that differ from what is live.</summary>
    public bool HasPendingChanges { get; init; }

    /// <summary>The site's default page layout (a page with no layout of its own renders in it).</summary>
    public bool IsSiteDefault { get; init; }

    public DateTime CreationDate { get; init; }
    public DateTime ModificationDate { get; init; }
}
