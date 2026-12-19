using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the article tables. Migrations only: code uses <see cref="CmsDbContext"/>.</summary>
public sealed class ArticlesMigrationsDbContext : CmsExtensionDbContext<ArticlesMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_Articles";

    public ArticlesMigrationsDbContext(DbContextOptions<ArticlesMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType) => entityType == typeof(ArticleDTO)
        || entityType == typeof(ArticleListDTO);
}
