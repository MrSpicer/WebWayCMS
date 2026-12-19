using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class MediaMigrationsDbContextFactory : IDesignTimeDbContextFactory<MediaMigrationsDbContext>
{
    public MediaMigrationsDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<MediaMigrationsDbContext>(MediaMigrationsDbContext.HistoryTable),
            [new AssemblyModelExtension(typeof(MediaMigrationsDbContext).Assembly)]);
}
