using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

public interface ICMSRouteService
{
    /// <summary>
    /// Matches <paramref name="path"/> against the routes of the current read context's variant chain, best culture
    /// first and each fallback culture after it (the default culture last).
    /// </summary>
    Task<CMSRouteMatchResult?> MatchRouteAsync(string path, CancellationToken ct = default);

    Task<List<CMSRouteDTO>> GetActiveRoutesAsync(CancellationToken ct = default);

    Task<List<CMSRouteDTO>> GetAllRoutesAsync(CancellationToken ct = default);

    Task<List<CMSRouteDTO>> GetByOwningContentAsync(Guid owningContentNodeId, CancellationToken ct = default);

    Task<CMSRouteDTO?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Whether no other route holds <paramref name="pattern"/> in the current write variant's culture, nor in a
    /// culture whose fallback chain overlaps it (one would shadow the other's URL in the fallback culture).
    /// </summary>
    Task<bool> IsPatternAvailableAsync(
        string pattern, Guid? excludeNodeId = null, Guid? excludeRouteId = null, CancellationToken ct = default,
        Guid? excludeRouteNodeId = null);

    Task<(bool Success, string? ErrorMessage, CMSRouteDTO? Route)> UpsertAsync(CMSRouteDTO route, CancellationToken ct = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);

    Task<bool> DeleteByOwningContentAsync(Guid owningContentNodeId, CancellationToken ct = default);

    /// <summary>Removes one owner's rows in one culture (a variant's publish/unpublish); returns whether any went.</summary>
    Task<bool> DeleteByOwningContentInCultureAsync(Guid owningContentNodeId, string culture, CancellationToken ct = default);

    Task<bool> DeleteByRouteNodeAsync(Guid routeNodeId, CancellationToken ct = default);

    /// <summary>
    /// Removes every row the nodes own (<see cref="CMSRouteDTO.OwningContentNodeId"/>, any culture) or project
    /// (<see cref="CMSRouteDTO.RouteNodeId"/>): the routes of items moved to the recycle bin. Returns how many went.
    /// </summary>
    Task<int> DeleteByNodesAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default);

    /// <summary>
    /// Removes every row owned by any of <paramref name="owningContentNodeIds"/> in one query (and one save
    /// when there is something to remove); returns how many rows went.
    /// </summary>
    Task<int> DeleteByOwningContentsAsync(IReadOnlyCollection<Guid> owningContentNodeIds, CancellationToken ct = default);

    /// <summary>Removes the listed owners' rows in one culture; returns how many rows went.</summary>
    Task<int> DeleteByOwningContentsInCultureAsync(IReadOnlyCollection<Guid> owningContentNodeIds, string culture, CancellationToken ct = default);
}
