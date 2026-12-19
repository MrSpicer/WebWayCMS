using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the media library's tables. Migrations only: code uses <see cref="CmsDbContext"/>.</summary>
public sealed class MediaMigrationsDbContext : CmsExtensionDbContext<MediaMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_Media";

    public MediaMigrationsDbContext(DbContextOptions<MediaMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType) => entityType == typeof(ImageDTO)
        || entityType == typeof(MediaBlobDTO)
        || entityType == typeof(MediaBlobBytesDTO);
}
