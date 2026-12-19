using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class ApiTokensMigrationsDbContextFactory : IDesignTimeDbContextFactory<ApiTokensMigrationsDbContext>
{
    public ApiTokensMigrationsDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<ApiTokensMigrationsDbContext>(ApiTokensMigrationsDbContext.HistoryTable), [ApiTokensMigrationsDbContext.ModelExtension]);
}
