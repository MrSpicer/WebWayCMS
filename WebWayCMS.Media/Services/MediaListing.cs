using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>Lists the media library for a user: the files they are served (<see cref="IMediaAccess"/>), a page at a time.</summary>
public static class MediaListing
{
    /// <summary>How many files are read and decided at a time.</summary>
    public const int BatchSize = 200;

    /// <summary>
    /// The library's files, newest first, without those the current user is not served; <paramref name="skip"/> and
    /// <paramref name="take"/> count only the files listed. Without <paramref name="access"/> (unit tests) it is the
    /// library's own page.
    /// </summary>
    public static async Task<IReadOnlyList<MediaBlobDTO>> ListVisibleAsync(
        this IMediaLibrary library, IMediaAccess? access, int skip, int take, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        if (access == null)
            return await library.ListAsync(skip, take, ct);

        var toSkip = Math.Max(skip, 0);
        take = Math.Max(take, 1);
        var page = new List<MediaBlobDTO>();
        for (var offset = 0; ; offset += BatchSize)
        {
            var batch = await library.ListAsync(offset, BatchSize, ct);
            var refused = await access.RefusedAsync(batch.Select(b => b.Hash).ToList(), ct);
            foreach (var blob in batch.Where(b => !refused.Contains(b.Hash)))
            {
                if (toSkip > 0)
                {
                    toSkip--;
                    continue;
                }
                page.Add(blob);
                if (page.Count == take)
                    return page;
            }
            if (batch.Count < BatchSize)
                return page;
        }
    }
}
