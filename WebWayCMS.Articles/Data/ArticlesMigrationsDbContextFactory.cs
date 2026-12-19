using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class ArticlesMigrationsDbContextFactory : IDesignTimeDbContextFactory<ArticlesMigrationsDbContext>
{
    public ArticlesMigrationsDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<ArticlesMigrationsDbContext>(ArticlesMigrationsDbContext.HistoryTable),
            [new AssemblyModelExtension(typeof(ArticlesMigrationsDbContext).Assembly)]);
}
