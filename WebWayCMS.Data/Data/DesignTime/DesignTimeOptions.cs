using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace WebWayCMS.Data.DesignTime;

/// <summary>The options <c>dotnet ef</c> builds a CMS context with. Nothing connects to a database.</summary>
[ExcludeFromCodeCoverage]
public static class DesignTimeOptions
{
    public static DbContextOptions<TContext> For<TContext>(string historyTable, Action<IServiceCollection>? configure = null) where TContext : DbContext
    {
        // Application services a context reads its model's shape from (Identity's options, for the accounts model).
        var services = new ServiceCollection();
        configure?.Invoke(services);

        return new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(DesignTimeConnection.String, b => b.MigrationsHistoryTable(historyTable))
            .UseApplicationServiceProvider(services.BuildServiceProvider())
            .Options;
    }
}
