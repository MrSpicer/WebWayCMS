using Microsoft.EntityFrameworkCore;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// <see cref="CmsExtensionDbContext{TSelf}"/> for tables that hang off a user: the model is the accounts model, and
/// only the tables the context <see cref="Owns"/> are migrated.
/// </summary>
public abstract class AccountsExtensionDbContext<TSelf> : AccountsDbContext
    where TSelf : AccountsExtensionDbContext<TSelf>
{
    protected AccountsExtensionDbContext(DbContextOptions<TSelf> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    /// <inheritdoc cref="CmsExtensionDbContext{TSelf}.Owns"/>
    protected virtual bool Owns(Type entityType) => entityType.Assembly == GetType().Assembly;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.MigrateOnly(Owns);
    }
}
