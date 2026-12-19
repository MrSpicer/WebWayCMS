using Microsoft.EntityFrameworkCore;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// Base class for a module's or host's migrations-only context over content tables. Its model is the whole content
/// model (so its tables can have foreign keys to the kernel's), but it migrates only the tables it
/// <see cref="Owns"/>. It is never injected; it exists so <c>dotnet ef migrations add</c> has a context to diff
/// against and the boot has one to migrate.
/// </summary>
public abstract class CmsExtensionDbContext<TSelf> : CmsDbContext
    where TSelf : CmsExtensionDbContext<TSelf>
{
    protected CmsExtensionDbContext(DbContextOptions<TSelf> options, IEnumerable<ICmsModelExtension> modelExtensions)
        : base(options, modelExtensions)
    {
    }

    /// <summary>
    /// Whether this context migrates <paramref name="entityType"/>'s table: when the class lives in the same assembly
    /// as the context. Override it when the entities and the context are in different assemblies.
    /// </summary>
    protected virtual bool Owns(Type entityType) => entityType.Assembly == GetType().Assembly;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.MigrateOnly(Owns);
    }
}
