namespace WebWayCMS.Services.Relations;

/// <summary>
/// Deletes a node (for good, or into the recycle bin) together with what its relations say must go with it, as one transaction: its
/// containment descendants (recursively) and the owned targets of everything deleted. A reference from
/// outside that set blocks the delete (<c>Restrict</c>) or is removed from its source (<c>Detach</c>).
/// </summary>
public interface IContentDeleteService
{
    /// <summary>
    /// Deletes <paramref name="nodeId"/> through <paramref name="deleteSelf"/> (the owning model's own
    /// delete) after its descendants. <c>DeletedDescendants</c> counts the containment descendants deleted, leaving out zones and zone
    /// items (a page delete counts its child pages).
    /// </summary>
    Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> DeleteAsync(
        Guid nodeId, Func<Guid, CancellationToken, Task<bool>> deleteSelf, CancellationToken ct = default);

    /// <summary>
    /// Moves <paramref name="nodeId"/> to the recycle bin with what a delete would take (the same set, checks and
    /// detaches), as one entry in one transaction: nothing is removed, every member is marked deleted and its routes go.
    /// </summary>
    Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> MoveToBinAsync(Guid nodeId, CancellationToken ct = default);
}
