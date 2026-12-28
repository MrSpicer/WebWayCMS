using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.EntityConfiguration;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the API token table, which has a foreign key to a user. Migrations only: code uses <see cref="AccountsDbContext"/>.</summary>
public sealed class ApiTokensMigrationsDbContext : AccountsExtensionDbContext<ApiTokensMigrationsDbContext>, ICatalogDbContext
{
    // The name every database has it under: changing it would run the migrations again.
    public new const string HistoryTable = "__EFMigrationsHistory_Mcp";

    public ApiTokensMigrationsDbContext(DbContextOptions<ApiTokensMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    // The assembly holds the account tables too, which AccountsDbContext migrates itself.
    protected override bool Owns(Type entityType) => entityType == typeof(ApiTokenDTO) || entityType == typeof(ApiTokenSiteDTO);
}
