namespace WebWayCMS.Data.Models;

/// <summary>A node one <see cref="RecycleBinEntryDTO"/> took: the deleted item or something that went with it.</summary>
public record RecycleBinEntryNodeDTO
{
    public Guid EntryId { get; set; }

    public Guid NodeId { get; set; }

    /// <summary>
    /// Its depth in the delete, the item at 0: a purge removes the deepest first, as the delete it replaces would have.
    /// </summary>
    public int Depth { get; set; }
}
