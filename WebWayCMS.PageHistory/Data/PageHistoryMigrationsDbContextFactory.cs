using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class PageHistoryMigrationsDbContextFactory : IDesignTimeDbContextFactory<PageHistoryMigrationsDbContext>
{
    public PageHistoryMigrationsDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<PageHistoryMigrationsDbContext>(PageHistoryMigrationsDbContext.HistoryTable),
            [new AssemblyModelExtension(typeof(PageHistoryMigrationsDbContext).Assembly)]);
}
