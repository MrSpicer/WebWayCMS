namespace WebWayCMS.Models.Shared;

/// <summary>
/// One variant of a content item as the admin and MCP report it: its culture and segment, whether it is live, and
/// its current draft (when it has one). A variant exists once it has at least one version; the default variant is
/// the site's default culture with the default segment.
/// </summary>
public sealed record ContentVariantSummary(
    string Culture,
    string Segment,
    bool IsPublished,
    bool HasDraft,
    int? CurrentVersionNumber)
{
    /// <summary>True for the site's default culture and default segment.</summary>
    public bool IsDefault => Culture.Length == 0 && Segment.Length == 0;
}
