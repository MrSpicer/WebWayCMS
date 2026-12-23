namespace WebWayCMS.Data.Models;

/// <summary>
/// One delete in the recycle bin: the item that was deleted (<see cref="NodeId"/>) and everything that went with it
/// (<see cref="Members"/>), or one translation of an item (<see cref="Culture"/>/<see cref="Segment"/> set). It is
/// restored or purged as a whole. Its nodes keep <see cref="ContentNode.IsDeleted"/>, which every read filters on; a
/// translation's versions carry <see cref="ContentVersion.RecycleBinEntryId"/> instead.
/// </summary>
public record RecycleBinEntryDTO
{
    public Guid Id { get; set; }

    /// <summary>The site of the deleted item, or null for a tenant-scoped type (as <see cref="ContentNode.SiteId"/>).</summary>
    public Guid? SiteId { get; set; }

    /// <summary>The item that was deleted.</summary>
    public Guid NodeId { get; set; }

    public string ContentTypeKey { get; set; } = string.Empty;

    /// <summary>The item's title when it was deleted.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The deleted translation's culture; null when the whole item was deleted.</summary>
    public string? Culture { get; set; }

    /// <summary>The deleted translation's segment; null when the whole item was deleted.</summary>
    public string? Segment { get; set; }

    public DateTime DeletedUtc { get; set; }

    /// <summary>The user who deleted it (a catalog user id, no foreign key), or null for the system.</summary>
    public Guid? DeletedBy { get; set; }

    /// <summary>Every node the delete took, the item itself included. Empty for a translation.</summary>
    public List<RecycleBinEntryNodeDTO> Members { get; set; } = new();
}
