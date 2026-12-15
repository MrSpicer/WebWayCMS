namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Reads the variants a set of content nodes has in one query, for the admin list "translations" tags (instead of a
/// full version-history read per row).
/// </summary>
public interface IContentVariantLookup
{
    /// <summary>
    /// Each node's variants (culture/segment), one entry per node that has any version; a node with no row is absent.
    /// The default variant is included when the node has one.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<ContentVariant>>> GetAsync(
        IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default);
}
