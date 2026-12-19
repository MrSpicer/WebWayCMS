using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WebWayCMS.Data.DesignTime;

/// <summary><see cref="DesignTimeOptions"/> for a context over the accounts model.</summary>
[ExcludeFromCodeCoverage]
public static class AccountsDesignTimeOptions
{
    public static DbContextOptions<TContext> For<TContext>(string historyTable) where TContext : DbContext
        => DesignTimeOptions.For<TContext>(historyTable, services => services.Configure<IdentityOptions>(o =>
        {
            // Identity takes the shape of its tables from its options: version 3 has the passkey table.
            o.Stores.MaxLengthForKeys = 128;
            o.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        }));
}
