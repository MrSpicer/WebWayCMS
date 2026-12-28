using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The published items of one content type, for code that knows the type only by its key: the content store's reads in the
/// read context, so with its version selection, parent visibility, permission checks and cache. Registered with every
/// content store, keyed by <see cref="KeyOf"/>.
/// </summary>
public interface IPublishedContentReader
{
    /// <summary>The service key of the reader of <paramref name="contentType"/>.</summary>
    static string KeyOf(string contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return contentType.ToLowerInvariant();
    }

    /// <summary>The item <paramref name="nodeId"/>, or null when it is not published, not visible or of another type.</summary>
    Task<IVersionedContent?> GetAsync(Guid nodeId, CancellationToken ct = default);

    /// <summary>Every item, newest first.</summary>
    Task<IReadOnlyList<IVersionedContent>> GetAllAsync(CancellationToken ct = default);
}
