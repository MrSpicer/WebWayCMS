using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>
/// The change feed the open editors poll: one row per committed content change by a user. Shared by every admin host
/// (the database by default, <see cref="EfContentActivityStore"/>); a host may register its own store.
/// </summary>
public interface IContentActivityStore
{
    /// <summary>Appends rows (their <see cref="ContentActivityDTO.Id"/> is assigned by the store).</summary>
    Task AppendAsync(IReadOnlyCollection<ContentActivityDTO> rows, CancellationToken ct = default);

    /// <summary>The newest row's id, or 0 when there is none: an editor's starting cursor.</summary>
    Task<long> GetCursorAsync(CancellationToken ct = default);

    /// <summary>
    /// The rows after <paramref name="afterId"/> on item <paramref name="nodeId"/>, or (when
    /// <paramref name="rootNodeId"/> is given) on that root or anywhere in its zone tree, oldest first, at most
    /// <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<ContentActivityDTO>> ListSinceAsync(Guid nodeId, Guid? rootNodeId, long afterId, int take, CancellationToken ct = default);

    /// <summary>Removes rows that occurred before <paramref name="beforeUtc"/>; returns how many.</summary>
    Task<int> PruneAsync(DateTime beforeUtc, CancellationToken ct = default);

    /// <summary>The user's change rows, newest first.</summary>
    Task<IReadOnlyList<ContentActivityDTO>> ListForUserAsync(string userId, CancellationToken ct = default);

    /// <summary>Removes every change row of <paramref name="userId"/>; returns how many.</summary>
    Task<int> DeleteForUserAsync(string userId, CancellationToken ct = default);
}
