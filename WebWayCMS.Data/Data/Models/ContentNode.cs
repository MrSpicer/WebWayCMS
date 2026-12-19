using System.Text.Json.Serialization;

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
    /// The <see cref="SiteDTO"/> the node belongs to, or null for a tenant-scoped content type (visible from every
    /// site of the tenant). Set once, when the node is created; a save never changes it.
    /// </summary>
    public Guid? SiteId { get; set; }

    public DateTime CreatedUtc { get; set; }

    public Guid? CreatedBy { get; set; }

    public bool IsDeleted { get; set; }

    /// <summary>Set when the node is created; a save never changes it.</summary>
    public bool IsArchived { get; set; }

    public bool IsHidden { get; set; }

    /// <summary>
    /// Every version of this node, across variants. A navigation only (no column): the variant fallback's anti-join
    /// and the node's history read it.
    /// </summary>
    /// <remarks>
    /// Excluded from the read cache's JSON round-trip: <see cref="ContentVersion.Node"/> is auto-included with a
    /// version and points back here, so serializing both would loop forever.
    /// </remarks>
    [JsonIgnore]
    public List<ContentVersion> Versions { get; set; } = new();
}
