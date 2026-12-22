using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Looks up items' creators, draft state and containment parents for a permission check.</summary>
public interface IContentAncestry
{
    /// <summary>The facts of <paramref name="nodeId"/> in <paramref name="variant"/>; <see cref="ContentItemFacts.None"/> for an unknown item.</summary>
    Task<ContentItemFacts> DescribeAsync(Guid nodeId, ContentVariant variant, CancellationToken ct = default);

    /// <summary>The facts of each existing item of <paramref name="nodeIds"/>, read together; unknown items are left out.</summary>
    Task<IReadOnlyDictionary<Guid, ContentItemFacts>> DescribeManyAsync(
        IReadOnlyCollection<Guid> nodeIds, ContentVariant variant, CancellationToken ct = default);

    /// <summary>The containment parents of <paramref name="nodeId"/>, nearest first.</summary>
    Task<IReadOnlyList<Guid>> AncestorsAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>Every item contained, at any depth, in one of <paramref name="nodeIds"/>, not counting them.</summary>
    Task<IReadOnlyCollection<Guid>> DescendantsAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default);
}
