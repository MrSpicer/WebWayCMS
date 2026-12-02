namespace WebWayCMS.Data.Services.ContentTypes;

/// <summary>
/// How many items of one content type exist (deleted ones left out): <see cref="Live"/> have a published version,
/// <see cref="DraftOnly"/> were never published (or are unpublished), and <see cref="Pending"/> are live with a
/// current draft that is not the published version (state-based, like the publish set).
/// </summary>
public sealed record ContentTypeCounts(int Total, int Live, int Pending)
{
    public static ContentTypeCounts Empty { get; } = new(0, 0, 0);

    public int DraftOnly => Total - Live;
}
