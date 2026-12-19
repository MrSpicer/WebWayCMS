using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Reads and writes the current site's rows of the JSON content seed ledger, mapping a stable seed key (and variant)
/// to the node it produced in that site.
/// </summary>
public interface IContentSeedRecordService
{
    /// <summary>The default variant's row for <paramref name="seedId"/>, or null.</summary>
    Task<ContentSeedRecordDTO?> GetAsync(Guid seedId, CancellationToken ct = default);

    /// <summary>The row for <paramref name="seedId"/> in the given variant, or null.</summary>
    Task<ContentSeedRecordDTO?> GetAsync(
        Guid seedId, string culture, string segment, CancellationToken ct = default);

    /// <summary>
    /// A row for <paramref name="seedId"/> in any variant: the default variant's when it exists, else the first
    /// variant row. An <c>@seed:</c> reference resolves to the node a seed id produced even when the item exists only
    /// in a non-default language.
    /// </summary>
    Task<ContentSeedRecordDTO?> GetAnyAsync(Guid seedId, CancellationToken ct = default);

    Task UpsertAsync(ContentSeedRecordDTO record, CancellationToken ct = default);
}
