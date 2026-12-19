using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.EntityConfiguration;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the API token table, which has a foreign key to a user. Migrations only: code uses <see cref="AccountsDbContext"/>.</summary>
public sealed class ApiTokensMigrationsDbContext : AccountsExtensionDbContext<ApiTokensMigrationsDbContext>, ICatalogDbContext
{
    public const string HistoryTable = "__EFMigrationsHistory_Mcp";

    public ApiTokensMigrationsDbContext(DbContextOptions<ApiTokensMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }
}
