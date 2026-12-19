using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class AccountsDbContextFactory : IDesignTimeDbContextFactory<AccountsDbContext>
{
    public AccountsDbContext CreateDbContext(string[] args)
        => new(AccountsDesignTimeOptions.For<AccountsDbContext>(AccountsDbContext.HistoryTable));
}
