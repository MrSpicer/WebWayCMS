namespace WebWayCMS.Models.Page;

public class PageTreeNode
{
    public string Path { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public Guid? PageNodeId { get; set; }
    public bool IsPublished { get; set; }
    public bool HasPendingChanges { get; set; }
    public bool IsHidden { get; set; }
    /// <summary>When the page's current version was written; null for path-only placeholder nodes.</summary>
    public DateTime? ModificationDate { get; set; }
    /// <summary>The page's descendant pages at every depth (its parent relation), deleted with it.</summary>
    public int DescendantCount { get; set; }
    /// <summary>
    /// The page's public URL in the selected culture (the admin list's View link): that culture's route pattern
    /// with its prefix, else (live through the fallback) the default pattern with the prefix. Empty when the page
    /// is not live; the default culture keeps the bare pattern.
    /// </summary>
    public string ViewUrl { get; set; } = string.Empty;
    /// <summary>
    /// The culture of the draft the row shows: the selected one, or the fallback's when the page is not translated
    /// into it (the admin list dims such a row and offers Translate).
    /// </summary>
    public string SourceCulture { get; set; } = string.Empty;
    /// <summary>See <see cref="SourceCulture"/>: the segment of the draft the row shows.</summary>
    public string SourceSegment { get; set; } = string.Empty;
    public List<PageTreeNode> Children { get; set; } = new();
}
