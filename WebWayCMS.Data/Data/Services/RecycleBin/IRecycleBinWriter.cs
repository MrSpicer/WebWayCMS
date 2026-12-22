namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>
/// A content type's store's part in the recycle bin (every <c>ContentStore&lt;T&gt;</c> is one): a restore or purge
/// reaches each item's store by its type.
/// </summary>
public interface IRecycleBinWriter
{
    /// <summary>
    /// Brings one variant of an item back as an unpublished draft: its published version is archived, the versions of the
    /// variant that are not in another bin entry lose their current-draft flag and their tag, and a new current draft
    /// copies <see cref="RestoredDraft.SourceVersionId"/> (state Draft, created now, so a publish date that passed while
    /// it was in the bin never fires). Joins the caller's transaction. False when the source version is not there.
    /// </summary>
    Task<bool> WriteRestoredDraftAsync(RestoredDraft draft, CancellationToken ct = default);

    /// <summary>
    /// Deletes for good the versions of a translation in the bin entry <paramref name="entryId"/>, with what refers to
    /// them (the page history entries that captured them). Joins the caller's transaction. False when the save failed.
    /// </summary>
    Task<bool> PurgeVersionsAsync(Guid entryId, CancellationToken ct = default);
}
