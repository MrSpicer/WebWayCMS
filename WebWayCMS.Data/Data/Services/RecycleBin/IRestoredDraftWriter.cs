namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>
/// Writes the draft a recycle bin restore brings back, for a content type's store (every <c>ContentStore&lt;T&gt;</c>
/// is one): the restore reaches each member's store by its type.
/// </summary>
public interface IRestoredDraftWriter
{
    /// <summary>
    /// Brings one variant of an item back as an unpublished draft: its published version is archived, the versions of the
    /// variant that are not in another bin entry lose their current-draft flag and their tag, and a new current draft
    /// copies <see cref="RestoredDraft.SourceVersionId"/> (state Draft, created now, so a publish date that passed while
    /// it was in the bin never fires). Joins the caller's transaction. False when the source version is not there.
    /// </summary>
    Task<bool> WriteRestoredDraftAsync(RestoredDraft draft, CancellationToken ct = default);
}
