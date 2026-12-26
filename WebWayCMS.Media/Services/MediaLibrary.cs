using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Catalogs media blobs and orchestrates the configured <see cref="IMediaBlobStore"/>.
/// Content-addressing is what makes this deduplicating: identical bytes always produce the same
/// hash, so re-uploading a file already in the library costs one row lookup and no new storage.
/// </summary>
public sealed class MediaLibrary : IMediaLibrary
{
    internal const string ReferencedMessage = "This image is still used by one or more content items.";

    /// <summary>Only items in the recycle bin still use it: purging them (or the bin's retention) frees it.</summary>
    internal const string ReferencedFromBinMessage =
        "This image is still used by items in the recycle bin. Delete them for good from the recycle bin first.";

    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<MediaLibrary>();
    private readonly CmsDbContext _context;
    private readonly IMediaBlobStore _blobStore;
    private readonly ICmsTransaction _transaction;

    public MediaLibrary(CmsDbContext context, IMediaBlobStore blobStore, ICmsTransaction transaction)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _blobStore = blobStore ?? throw new ArgumentNullException(nameof(blobStore));
        _transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
    }

    public string ComputeHash(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    public async Task<(bool Success, string? ErrorMessage, MediaBlobDTO? Blob)> AddAsync(
        byte[] bytes, string contentType, string originalFileName, int width, int height, CancellationToken ct = default)
    {
        if (bytes == null || bytes.Length == 0) return (false, "A media file cannot be empty.", null);
        if (string.IsNullOrWhiteSpace(contentType)) return (false, "A media content type is required.", null);

        var hash = ComputeHash(bytes);

        var existing = await _context.Set<MediaBlobDTO>()
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Hash == hash, ct);

        if (existing != null)
            return (true, null, existing);

        var put = await _blobStore.PutAsync(hash, bytes, ct);
        if (!put.Success)
            return (false, put.ErrorMessage, null);

        var blob = new MediaBlobDTO
        {
            Hash = hash,
            ContentType = contentType,
            ByteLength = bytes.LongLength,
            Width = width,
            Height = height,
            OriginalFileName = originalFileName ?? string.Empty,
            CreatedUtc = DateTime.UtcNow
        };

        _context.Set<MediaBlobDTO>().Add(blob);
        try
        {
            await _context.SaveChangesAsync(ct);
        }
        // A concurrent upload of the same file cataloged it first: the database reports the primary key
        // (DbUpdateException); the InMemory provider throws from its store or the change tracker instead.
        // The winner's row describes the same bytes, so it is this upload's result too.
        catch (Exception ex) when (ex is DbUpdateException or ArgumentException or InvalidOperationException)
        {
            _context.Entry(blob).State = EntityState.Detached;
            var winner = await _context.Set<MediaBlobDTO>()
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Hash == hash, ct);
            if (winner == null)
                throw;
            return (true, null, winner);
        }

        return (true, null, blob);
    }

    public Task<MediaBlobDTO?> GetMetadataAsync(string hash, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(hash)
            ? Task.FromResult<MediaBlobDTO?>(null)
            : _context.Set<MediaBlobDTO>().AsNoTracking().FirstOrDefaultAsync(b => b.Hash == hash, ct);

    public Task<List<MediaBlobDTO>> ListAsync(int skip = 0, int take = 100, CancellationToken ct = default) =>
        _context.Set<MediaBlobDTO>()
            .AsNoTracking()
            .OrderByDescending(b => b.CreatedUtc)
            .ThenBy(b => b.Hash)
            .Skip(skip < 0 ? 0 : skip)
            .Take(take < 1 ? 1 : take)
            .ToListAsync(ct);

    public async Task<MediaLibrarySummary> GetSummaryAsync(CancellationToken ct = default)
    {
        var blobs = _context.Set<MediaBlobDTO>().AsNoTracking();
        var count = await blobs.CountAsync(ct);
        var totalBytes = count == 0 ? 0 : await blobs.SumAsync(b => b.ByteLength, ct);
        return new MediaLibrarySummary(count, totalBytes);
    }

    public Task<byte[]?> GetBytesAsync(string hash, CancellationToken ct = default) =>
        _blobStore.GetAsync(hash, ct);

    /// <remarks>
    /// The reference check and the catalog delete run in one transaction; the bytes go only after it
    /// committed (the blob store may not be the database), so a failed catalog save never strands a row
    /// without bytes. The check gives the friendly answer; the foreign key from <c>Images.BlobHash</c> is
    /// what decides a delete racing an image save: the database refuses the delete, which is then
    /// reported as still referenced.
    /// </remarks>
    public async Task<(bool Success, string? ErrorMessage)> DeleteAsync(string hash, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(hash)) return (false, "A media blob hash is required.");

        DbUpdateException? refused = null;
        var removed = await _transaction.RunWithResultAsync(async token =>
        {
            // Any version referencing the blob counts, not just the published one — an editor can still
            // restore an older version, and that version's image must not have been deleted underneath it.
            if (await ReferenceAsync(hash, token) is { } referenced)
                return (false, referenced);

            var blob = await _context.Set<MediaBlobDTO>().FirstOrDefaultAsync(b => b.Hash == hash, token);
            if (blob == null) return (false, "That image no longer exists.");

            _context.Set<MediaBlobDTO>().Remove(blob);
            try
            {
                await _context.SaveChangesAsync(token);
            }
            catch (DbUpdateException ex)
            {
                // Rolled back by the transaction; whether an image save won is only readable after that.
                refused = ex;
                return (false, null);
            }
            return (true, (string?)null);
        }, ct);

        if (refused != null)
        {
            if (await ReferenceAsync(hash, ct) is { } referenced)
                return (false, referenced);
            ExceptionDispatchInfo.Throw(refused);
        }

        if (!removed.Success)
            return removed;

        // The catalog row is gone for good; a cancellation now would only strand the bytes.
        try
        {
            await _blobStore.DeleteAsync(hash, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Media blob {Hash} was removed from the catalog but its bytes could not be deleted.", hash);
        }

        return (true, null);
    }

    /// <summary>Why a blob is still in use (an image version of any site references it), or null when it is not.</summary>
    private async Task<string?> ReferenceAsync(string hash, CancellationToken ct)
    {
        var users = _context.Set<ImageDTO>().IgnoreQueryFilters(CmsQueryFilters.SiteOnly).Where(i => i.BlobHash == hash);
        if (!await users.AnyAsync(ct))
            return null;
        return await users.AnyAsync(i => !i.Version.Node.IsDeleted, ct) ? ReferencedMessage : ReferencedFromBinMessage;
    }
}
