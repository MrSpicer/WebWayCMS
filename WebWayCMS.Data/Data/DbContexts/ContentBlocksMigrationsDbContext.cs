using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the content block table. Migrations only: code uses <see cref="CmsDbContext"/>.</summary>
public sealed class ContentBlocksMigrationsDbContext : CmsExtensionDbContext<ContentBlocksMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_ContentBlocks";

    public ContentBlocksMigrationsDbContext(DbContextOptions<ContentBlocksMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType) => entityType == typeof(ContentBlockDTO);
}
