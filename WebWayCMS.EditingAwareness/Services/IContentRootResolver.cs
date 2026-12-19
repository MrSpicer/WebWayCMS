namespace WebWayCMS.Data.Services.Editing;

/// <summary>Finds the page or page layout whose zone tree an item belongs to.</summary>
public interface IContentRootResolver
{
    /// <summary>
    /// The roots of item <paramref name="nodeId"/> of type <paramref name="contentTypeKey"/>: the item itself for a
    /// page or page layout, the roots holding its zone for a zone item, the roots holding a zone, and none for
    /// anything else (or an item that no longer exists).
    /// </summary>
    Task<IReadOnlyList<Guid>> GetRootsAsync(string contentTypeKey, Guid nodeId, CancellationToken ct = default);
}
