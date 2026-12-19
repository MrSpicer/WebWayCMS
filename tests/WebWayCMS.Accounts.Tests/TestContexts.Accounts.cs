using Microsoft.EntityFrameworkCore.Diagnostics;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Tests;

internal static partial class TestContexts
{
    /// <summary>The accounts context over <paramref name="db"/>, with the tables the module under test adds to it.</summary>
    public static AccountsDbContext Accounts(string db, params IInterceptor[] interceptors) =>
        new(Options<AccountsDbContext>(db, interceptors), [new ModuleModelExtension(typeof(AccountsDbContext))]);
}
