using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the page history tables. Migrations only: code uses <see cref="CmsDbContext"/>.</summary>
public sealed class PageHistoryMigrationsDbContext : CmsExtensionDbContext<PageHistoryMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_PageHistory";

    public PageHistoryMigrationsDbContext(DbContextOptions<PageHistoryMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType) => entityType == typeof(PageSetSnapshot)
        || entityType == typeof(PageSetSnapshotItem);
}
