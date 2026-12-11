namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// A content seed document: a list of content items (top-level items and zone items) to create or update, and
/// optionally the site they belong to.
/// </summary>
public sealed class ContentSeedDocument
{
    /// <summary>The installation's site (see <see cref="ContentSeedSite"/>); null when the document declares none.</summary>
    public ContentSeedSite? Site { get; set; }

    public List<ContentSeedItem>? Items { get; set; } = new();
}
