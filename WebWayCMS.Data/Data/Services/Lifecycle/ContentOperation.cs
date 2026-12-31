using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>A content action as its caller names it; the gate adds the actor (see <see cref="ContentLifecycleRequest"/>).</summary>
/// <param name="Action">What is asked.</param>
/// <param name="ContentTypeKey">
/// The content type of the item acted on (e.g. <c>pages</c>, <c>contentzoneitems</c>); for a
/// <see cref="ContentLifecycleAction.Reorder"/>, the type of the children reordered.
/// </param>
/// <param name="NodeId">
/// The item acted on; null when it does not exist yet (a create) or is unknown (a version that could not be found).
/// For a <see cref="ContentLifecycleAction.Reorder"/> it is the parent (e.g. the zone) whose children are reordered.
/// </param>
/// <param name="RootNodeId">
/// The page or page layout the item belongs to, for a zone item or zone; null otherwise or when unknown.
/// </param>
/// <param name="ComponentKey">
/// The component the item has once written (a zone item's widget, a page's page type), when the write names one; null
/// to keep the stored one.
/// </param>
/// <param name="ParentNodeId">
/// The item a create puts the new item in (a zone item's zone, an article's list), so that its rules count; for an existing
/// item, the other parent the action puts it under, which needs a create there too. Null when unknown or unchanged.
/// </param>
public readonly record struct ContentOperation(
    ContentLifecycleAction Action,
    string ContentTypeKey,
    Guid? NodeId = null,
    Guid? RootNodeId = null,
    ContentVariant Variant = default,
    string? ComponentKey = null,
    Guid? RecycleBinEntryId = null,
    Guid? ParentNodeId = null);
