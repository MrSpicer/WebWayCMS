using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WebWayCMS.Data.DesignTime;

/// <summary>The options <c>dotnet ef</c> builds a CMS context with. Nothing connects to a database.</summary>
[ExcludeFromCodeCoverage]
public static class DesignTimeOptions
{
    public static DbContextOptions<TContext> For<TContext>(string historyTable) where TContext : DbContext
    {
        // Identity takes the shape of its tables from its options: version 3 has the passkey table.
        var services = new ServiceCollection()
            .Configure<IdentityOptions>(o =>
            {
                o.Stores.MaxLengthForKeys = 128;
                o.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
            })
            .BuildServiceProvider();

        return new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(DesignTimeConnection.String, b => b.MigrationsHistoryTable(historyTable))
            .UseApplicationServiceProvider(services)
            .Options;
    }
}
