using System.Text.Json.Serialization;

namespace WebWayCMS.Data.Models;

/// <summary>
/// One row per version, per variant. Identity and version are split: the shared identity lives on
/// <see cref="ContentNode"/> while the mutable, versioned data lives here.
/// </summary>
public record ContentVersion
{
    public Guid Id { get; set; }

    public Guid NodeId { get; set; }

    public ContentNode Node { get; set; } = null!;

    public int VersionNumber { get; set; }

    /// <summary>Variant axis. Non-nullable with "" sentinel — see the PostgreSQL NULLS DISTINCT note.</summary>
    public string Culture { get; set; } = string.Empty;

    /// <summary>Variant axis. "" = default segment.</summary>
    public string Segment { get; set; } = string.Empty;

    public ContentVersionState State { get; set; }

    /// <summary>Exactly one per (NodeId, Culture, Segment).</summary>
    public bool IsCurrentDraft { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    public Guid? CreatedBy { get; set; }

    public DateTime CreatedUtc { get; set; }

    public Guid? PublishedBy { get; set; }

    public DateTime? PublishedUtc { get; set; }

    /// <summary>
    /// When this version is to be published (UTC). A schedule only when later than <see cref="CreatedUtc"/>; reads never
    /// filter on it (see <c>Services.Scheduling.ContentScheduleQueries</c>).
    /// </summary>
    public DateTime? PublishStartUtc { get; set; }

    /// <summary>When the live version is to be taken down (UTC). A schedule only when later than <see cref="PublishedUtc"/>.</summary>
    public DateTime? PublishEndUtc { get; set; }

    public string? ChangeNote { get; set; }

    public Guid ChangeSetId { get; set; }

    /// <summary>
    /// The recycle bin entry of a deleted translation: its versions stay, out of every read, until it is restored or
    /// purged. Null otherwise (a whole deleted item is marked on its node).
    /// </summary>
    public Guid? RecycleBinEntryId { get; set; }

    public List<CustomField> CustomFields { get; set; } = new();

    /// <summary>The relations this version owns (auto-included with the version).</summary>
    public List<ContentRelation> Relations { get; set; } = new();

    /// <summary>
    /// Not mapped. The relations a caller wrote for the next save, by name: the store starts the new
    /// version from a baseline (the current draft's relations on an edit, none on a create) and replaces
    /// only the names written here, so a write path that never mentions a relation can't drop it. Written
    /// through <see cref="ContentVersionRelations"/>, which replaces the dictionary rather than mutating
    /// it, so a <c>with</c> copy never shares writes with its original.
    /// </summary>
    /// <remarks>Excluded from the read cache's JSON round-trip: it is the pending overlay, not the stored version.</remarks>
    [JsonIgnore]
    public IReadOnlyDictionary<string, IReadOnlyList<RelationWrite>> RelationWrites { get; set; }
        = new Dictionary<string, IReadOnlyList<RelationWrite>>();
}
