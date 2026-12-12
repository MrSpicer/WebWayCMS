namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// Where <see cref="ContentStore{T}"/> reports each successful write. A write inside a transaction counts only
/// once the transaction commits (a rollback drops it).
/// </summary>
public interface IContentChangeRecorder
{
    Task RecordAsync(ContentChange change, CancellationToken ct = default);
}
