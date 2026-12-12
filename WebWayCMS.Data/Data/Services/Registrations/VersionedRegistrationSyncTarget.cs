using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Services.Registrations;

/// <summary>
/// A versioned registration table (widgets, page types, content types). Code-owned columns are written to every
/// version row in place rather than through the store: saving a draft would mint a version per boot, and
/// publishing it would also publish an admin's in-progress edit. A new registration is saved and published, each
/// as a system action through the content lifecycle gate.
/// </summary>
public sealed class VersionedRegistrationSyncTarget<T> : IRegistrationSyncTarget<T> where T : class, IVersionedContent
{
    private readonly CmsDbContext _context;
    private readonly IContentStore<T> _store;
    private readonly Func<T, string> _keyOf;
    private readonly IContentLifecycle _lifecycle;
    private readonly string _contentTypeKey;

    /// <param name="lifecycle">The content lifecycle gate the inserts run through; null runs them ungated.</param>
    /// <param name="contentTypeKey">The registration table's content type key, as the gate names it.</param>
    public VersionedRegistrationSyncTarget(
        CmsDbContext context, IContentStore<T> store, Func<T, string> keyOf,
        IContentLifecycle? lifecycle = null, string? contentTypeKey = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _keyOf = keyOf ?? throw new ArgumentNullException(nameof(keyOf));
        _lifecycle = lifecycle ?? PassThroughContentLifecycle.Instance;
        _contentTypeKey = contentTypeKey ?? typeof(T).Name;
    }

    public string KeyOf(T row) => _keyOf(row);

    public async Task<IReadOnlyList<T>> LoadRowsAsync(CancellationToken ct = default)
        => await _context.Set<T>().Where(e => !e.Version.Node.IsDeleted).ToListAsync(ct);

    public async Task SaveCodeOwnedChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
        _context.ChangeTracker.Clear();
    }

    public async Task<(bool Success, string? ErrorMessage)> InsertAsync(T row, CancellationToken ct = default)
    {
        var saved = await _lifecycle.RunAsSystemAsync(
            new ContentOperation(ContentLifecycleAction.Save, _contentTypeKey),
            c => _store.SaveDraftAsync(row, null, c),
            reason => new ContentWriteResult(false, reason), ct);
        if (!saved.Success)
            return (false, saved.ErrorMessage);

        var published = await _lifecycle.RunAsSystemAsync(
            new ContentOperation(ContentLifecycleAction.Publish, _contentTypeKey, saved.NodeId),
            c => _store.PublishAsync(saved.NodeId, c),
            reason => new ContentWriteResult(false, reason), ct);
        return (published.Success, published.ErrorMessage);
    }
}
