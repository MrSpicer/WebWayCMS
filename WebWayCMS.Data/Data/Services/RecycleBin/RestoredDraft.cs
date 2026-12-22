namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>
/// The current draft a restore brings back for one variant of an item: a copy of <see cref="SourceVersionId"/>, with
/// what the restore changes on it.
/// </summary>
/// <param name="SourceVersionId">The version the draft copies (the variant's current draft when it was deleted).</param>
/// <param name="EntryId">The bin entry restored: the variant's versions tagged with it come back with the draft.</param>
/// <param name="Slug">A new slug when the old one was taken while the item was in the bin; null keeps it.</param>
/// <param name="Parent">A new parent when the old one is gone; null keeps the parent.</param>
public sealed record RestoredDraft(Guid SourceVersionId, Guid EntryId, string? Slug = null, RestoredParent? Parent = null);
