namespace WebWayCMS.Data.Services.Redaction;

/// <summary>Replaces chosen text in every version of one item, through the content lifecycle gate.</summary>
public interface IContentRedactionService
{
    /// <summary>
    /// Replaces every case-insensitive occurrence of <paramref name="searchText"/> with <paramref name="replacement"/>
    /// in every version (all variants and states) of <paramref name="nodeId"/>'s item, its string fields, JSON values,
    /// custom fields, relation qualifiers, affected routes and page-history hashes, and marks its seed ledger rows
    /// redacted.
    /// </summary>
    Task<ContentRedactionResult> RedactAsync(
        string contentType, Guid nodeId, string searchText, string replacement, CancellationToken ct = default);
}
