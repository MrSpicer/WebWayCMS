using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Services;

/// <inheritdoc />
public sealed class MediaAccess : IMediaAccess
{
    /// <summary>The image content type.</summary>
    public const string ImageContentType = "images";

    private readonly CmsDbContext _context;
    private readonly IContentPermissionFilters _filters;
    public MediaAccess(CmsDbContext context, IContentPermissionFilters filters)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _filters = filters ?? throw new ArgumentNullException(nameof(filters));
    }

    public async Task<MediaAccessLevel> CheckAsync(string hash, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hash);
        var images = await LiveImages().Where(i => i.BlobHash == hash).ToListAsync(ct);
        if (images.Count == 0 || await _filters.AnyVisibleToEveryoneAsync(ImageContentType, images, ct))
            return MediaAccessLevel.Public;
        using (_filters.UsePublic())
            return (await _filters.VisibleAsync(ImageContentType, images, ct)).Count > 0 ? MediaAccessLevel.Private : MediaAccessLevel.Refused;
    }

    public async Task<IReadOnlySet<string>> RefusedAsync(IReadOnlyCollection<string> hashes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        var asked = hashes.ToList();
        var images = await LiveImages().Where(i => asked.Contains(i.BlobHash)).ToListAsync(ct);
        var refused = images.Select(i => i.BlobHash).ToHashSet(StringComparer.Ordinal);
        using (_filters.UsePublic())
            refused.ExceptWith((await _filters.VisibleAsync(ImageContentType, images, ct)).Select(i => i.BlobHash));
        // A file everyone may view is served to a user whose own role is refused it, too.
        foreach (var file in images.Where(i => refused.Contains(i.BlobHash)).GroupBy(i => i.BlobHash).ToList())
            if (await _filters.AnyVisibleToEveryoneAsync(ImageContentType, file.ToList(), ct))
                refused.Remove(file.Key);
        return refused;
    }

    /// <summary>
    /// The versions a visitor could be shown: each live image's current draft and published version. An older version alone
    /// does not make a file an image's.
    /// </summary>
    private IQueryable<ImageDTO> LiveImages()
        => _context.Set<ImageDTO>().AsNoTracking()
            .Include(i => i.Version)
            .Where(i => !i.Version.Node.IsDeleted
                && (i.Version.IsCurrentDraft || i.Version.State == ContentVersionState.Published));
}
