namespace WebWayCMS.Services.WidgetInheritance;

/// <summary>The saved ancestors of a zone item, read from current drafts (admin mode).</summary>
public interface IWidgetAncestry
{
    /// <summary>
    /// The ancestors of the item <paramref name="itemNodeId"/>, or of an item about to be added to
    /// <paramref name="zoneNodeId"/> (which wins when both are given): each container item up the zone tree,
    /// then the page, nearest first. Empty for a top-level global zone, an unknown node, or neither id.
    /// </summary>
    Task<IReadOnlyList<WidgetAncestor>> GetAncestorsAsync(Guid? itemNodeId, Guid? zoneNodeId, CancellationToken ct = default);
}
