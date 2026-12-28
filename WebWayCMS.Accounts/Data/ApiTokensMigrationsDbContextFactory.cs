using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class ApiTokensMigrationsDbContextFactory : IDesignTimeDbContextFactory<ApiTokensMigrationsDbContext>
{
    public ApiTokensMigrationsDbContext CreateDbContext(string[] args)
        => new(AccountsDesignTimeOptions.For<ApiTokensMigrationsDbContext>(ApiTokensMigrationsDbContext.HistoryTable),
            [new AssemblyModelExtension(typeof(ApiTokensMigrationsDbContext).Assembly, typeof(AccountsDbContext))]);
}
