using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.PageSets;

/// <summary>An earlier state of a page set, as far as previewing it needs: its root, the root's version and the variant.</summary>
public sealed record PageSetSnapshotReference(Guid RootNodeId, Guid RootVersionId, ContentVariant Variant);
