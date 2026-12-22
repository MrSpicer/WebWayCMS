using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>
/// The recycle bin's storage: moves deleted items into it. A deleted item is kept whole (its versions, relations and
/// history), out of every read, until it is restored or purged.
/// </summary>
public interface IRecycleBinStore
{
    /// <summary>
    /// Moves an item and what goes with it to the bin as one entry: marks every member deleted, removes their route rows,
    /// and records one <c>Deleted</c> change per member. Members already deleted (in an entry of their own) are left out.
    /// Null when the item (<paramref name="members"/>' depth 0) is not there or already deleted. Saves, but opens no
    /// transaction: the caller's delete runs in one.
    /// </summary>
    Task<RecycleBinEntryDTO?> MoveAsync(IReadOnlyList<RecycleBinMember> members, CancellationToken ct = default);
}
