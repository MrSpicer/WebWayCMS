using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class ContentBlocksMigrationsDbContextFactory : IDesignTimeDbContextFactory<ContentBlocksMigrationsDbContext>
{
    public ContentBlocksMigrationsDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<ContentBlocksMigrationsDbContext>(ContentBlocksMigrationsDbContext.HistoryTable),
            [new AssemblyModelExtension(typeof(ContentBlocksMigrationsDbContext).Assembly)]);
}
