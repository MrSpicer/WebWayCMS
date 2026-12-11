namespace WebWayCMS.Data.Models;

/// <summary>
/// One row per logical content item — the stable identity that never changes across versions.
/// Every cross-entity foreign key points here, never at a version row.
/// </summary>
public record ContentNode
{
    /// <summary>Stable identity (replaces the old MasterId).</summary>
    public Guid Id { get; set; }

    /// <summary>The content type this node belongs to, e.g. "pages", "articles", "contentzones".</summary>
    public string ContentTypeKey { get; set; } = string.Empty;

    /// <summary>
    /// The <see cref="SiteDTO"/> the node belongs to. Set once, when the node is created (the current site); a save
    /// never changes it.
    /// </summary>
    public Guid SiteId { get; set; }

    public DateTime CreatedUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public bool IsDeleted { get; set; }

    /// <summary>Set when the node is created; a save never changes it.</summary>
    public bool IsArchived { get; set; }

    public bool IsHidden { get; set; }
}
