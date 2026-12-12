namespace WebWayCMS.Data.Services;

/// <summary>
/// Where a zone sits, for admin lists: its slot and its owner (a page, a page layout or a container item) with the
/// owner's content type key and current-draft title. An owner node that is gone has a null type key and title.
/// </summary>
public sealed record ZoneOwnerSummary
{
    public Guid ZoneNodeId { get; init; }
    public string SlotName { get; init; } = string.Empty;
    public Guid OwnerNodeId { get; init; }

    /// <summary>The owner node's content type key; null when the owner node no longer exists.</summary>
    public string? OwnerContentTypeKey { get; init; }

    /// <summary>The owner's current-draft title (empty for a zone item, which carries none); null when it is gone.</summary>
    public string? OwnerTitle { get; init; }
}
