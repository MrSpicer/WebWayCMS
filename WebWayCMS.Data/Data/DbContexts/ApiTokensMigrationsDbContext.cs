using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.EntityConfiguration;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>Migrates the API token table, which has a foreign key to a user. Migrations only: code uses <see cref="AccountsDbContext"/>.</summary>
public sealed class ApiTokensMigrationsDbContext : AccountsExtensionDbContext<ApiTokensMigrationsDbContext>
{
    public const string HistoryTable = "__EFMigrationsHistory_Mcp";

    /// <summary>Adds the token table to the accounts model.</summary>
    public static readonly ICmsModelExtension ModelExtension = new DelegateModelExtension(
        model => model.ApplyConfiguration(new ApiTokenDTOEntityConfiguration()), typeof(AccountsDbContext));

    public ApiTokensMigrationsDbContext(DbContextOptions<ApiTokensMigrationsDbContext> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    protected override bool Owns(Type entityType) => entityType == typeof(ApiTokenDTO);
}
