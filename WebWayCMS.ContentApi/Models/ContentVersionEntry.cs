using WebWayCMS.Data.Models;

namespace WebWayCMS.ContentApi.Models;

/// <summary>One version of an item. A page's or container's history also lists the widgets in it, each with its own <paramref name="ItemId"/>.</summary>
public sealed record ContentVersionEntry(
    Guid VersionId, Guid ItemId, int VersionNumber, string Title, ContentVersionState State, bool IsLatest, bool IsPublished,
    DateTime CreatedUtc, Guid? CreatedBy, string? ChangeNote, string Culture, string Segment);
