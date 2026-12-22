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
        // The versions a visitor could be shown: each live image's current draft and published version. An older version
        // alone does not make a file an image's.
        var images = await _context.Set<ImageDTO>().AsNoTracking()
            .Include(i => i.Version)
            .Where(i => i.BlobHash == hash
                && !i.Version.Node.IsDeleted
                && (i.Version.IsCurrentDraft || i.Version.State == ContentVersionState.Published))
            .ToListAsync(ct);
        if (images.Count == 0 || await _filters.AnyVisibleToEveryoneAsync(ImageContentType, images, ct))
            return MediaAccessLevel.Public;
        using (_filters.UsePublic())
            return (await _filters.VisibleAsync(ImageContentType, images, ct)).Count > 0 ? MediaAccessLevel.Private : MediaAccessLevel.Refused;
    }
}
