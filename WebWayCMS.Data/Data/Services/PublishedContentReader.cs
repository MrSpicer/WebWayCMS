using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <inheritdoc cref="IPublishedContentReader"/>
/// <remarks>It refuses to answer in a draft or history preview, whose read context selects unpublished versions.</remarks>
public sealed class PublishedContentReader<T> : IPublishedContentReader where T : class, IVersionedContent
{
    private readonly IContentStore<T> _store;
    private readonly IContentReadContext _context;

    public PublishedContentReader(IContentStore<T> store, IContentReadContext context)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<IVersionedContent?> GetAsync(Guid nodeId, CancellationToken ct = default)
    {
        EnsurePublished();
        return await _store.GetAsync(nodeId, ct);
    }

    public async Task<IReadOnlyList<IVersionedContent>> GetAllAsync(CancellationToken ct = default)
    {
        EnsurePublished();
        return await _store.GetAllAsync(ct);
    }

    private void EnsurePublished()
    {
        if (_context.Mode != ContentReadMode.Published)
            throw new InvalidOperationException("Published content cannot be read in a preview.");
    }
}
