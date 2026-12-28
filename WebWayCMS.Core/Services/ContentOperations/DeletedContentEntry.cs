namespace WebWayCMS.Services.ContentOperations;

/// <summary>A recycle bin entry: one delete, with the items it took (<see cref="ItemCount"/>, the item itself included).</summary>
/// <param name="Culture">For a deleted translation, its culture (and <paramref name="Segment"/>); null for a whole item.</param>
public sealed record DeletedContentEntry(
    Guid EntryId, Guid NodeId, string ContentType, string Title, string? Culture, string? Segment, DateTime DeletedUtc,
    Guid? DeletedBy, int ItemCount);
