using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class KernelMigrationsDbContextFactory : IDesignTimeDbContextFactory<KernelMigrationsDbContext>
{
    public KernelMigrationsDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<KernelMigrationsDbContext>(KernelMigrationsDbContext.HistoryTable), []);
}
