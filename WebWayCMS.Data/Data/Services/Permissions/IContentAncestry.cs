using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Looks up an item's creator, draft state and containment parents for a permission check.</summary>
public interface IContentAncestry
{
    /// <summary>The facts of <paramref name="nodeId"/> in <paramref name="variant"/>; <see cref="ContentItemFacts.None"/> for an unknown item.</summary>
    Task<ContentItemFacts> DescribeAsync(Guid nodeId, ContentVariant variant, CancellationToken ct = default);

    /// <summary>The containment parents of <paramref name="nodeId"/>, nearest first.</summary>
    Task<IReadOnlyList<Guid>> AncestorsAsync(Guid nodeId, CancellationToken ct = default);
}
