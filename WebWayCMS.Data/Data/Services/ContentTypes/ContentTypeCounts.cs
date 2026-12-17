namespace WebWayCMS.Data.Services.ContentTypes;

/// <summary>
/// How many items of one content type exist (deleted ones left out): <see cref="Live"/> have a published version,
/// <see cref="DraftOnly"/> were never published (or are unpublished), and <see cref="Pending"/> are live with a
/// current draft that is not the published version (state-based, like the publish set).
/// <see cref="NotTranslated"/> is set only by a variant read: the items that exist in the default variant but
/// have no version in the counted one. In a variant read <see cref="Total"/> counts the items that do.
/// </summary>
public sealed record ContentTypeCounts(int Total, int Live, int Pending, int NotTranslated = 0)
{
    public static ContentTypeCounts Empty { get; } = new(0, 0, 0);

    public int DraftOnly => Total - Live;
}
