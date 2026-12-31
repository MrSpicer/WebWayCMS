using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>A content action and who asks for it: what guards decide on and what an event reports.</summary>
/// <param name="Action">What is asked.</param>
/// <param name="ContentTypeKey">The content type of the item acted on.</param>
/// <param name="NodeId">The item acted on; null for a create.</param>
/// <param name="RootNodeId">The owning page or page layout of a zone item or zone; null otherwise.</param>
/// <param name="Actor">Who asks.</param>
/// <param name="ComponentKey">The component the write gives the item (<see cref="ContentOperation.ComponentKey"/>).</param>
/// <param name="ParentNodeId">The item a create puts the new item in, or the other parent an existing item is put under (<see cref="ContentOperation.ParentNodeId"/>).</param>
public sealed record ContentLifecycleRequest(
    ContentLifecycleAction Action,
    string ContentTypeKey,
    Guid? NodeId,
    Guid? RootNodeId,
    ContentActor Actor,
    ContentVariant Variant = default,
    string? ComponentKey = null,
    Guid? RecycleBinEntryId = null,
    Guid? ParentNodeId = null)
{
    /// <summary>The request for <paramref name="operation"/> by <paramref name="actor"/>.</summary>
    public static ContentLifecycleRequest For(ContentOperation operation, ContentActor actor)
        => new(operation.Action, operation.ContentTypeKey, operation.NodeId, operation.RootNodeId, actor, operation.Variant,
            operation.ComponentKey, operation.RecycleBinEntryId, operation.ParentNodeId);
}
