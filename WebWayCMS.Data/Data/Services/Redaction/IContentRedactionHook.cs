namespace WebWayCMS.Data.Services.Redaction;

/// <summary>
/// A package's part of personal-data redaction that lives outside the content rows themselves (page-history hashes and
/// notes). Called inside the redaction transaction after the versions are saved; the hook updates its tracked rows and
/// the service saves them.
/// </summary>
public interface IContentRedactionHook
{
    Task RedactAsync(
        Guid nodeId, IReadOnlyCollection<Guid> versionIds, string searchText, string replacement, CancellationToken ct = default);
}
