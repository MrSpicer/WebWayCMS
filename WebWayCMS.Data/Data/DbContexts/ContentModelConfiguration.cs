using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

public static class ContentModelConfiguration
{
    public static void ConfigureContentLink<T>(this EntityTypeBuilder<T> entity) where T : class, IVersionedContent
    {
        entity.HasKey(e => e.VersionId);
        entity.HasOne(e => e.Version)
              .WithOne()
              .HasForeignKey<T>(e => e.VersionId)
              .OnDelete(DeleteBehavior.Cascade);
        entity.Navigation(e => e.Version).AutoInclude();
    }

    /// <summary>
    /// The catalog columns every registration table shares (<see cref="IRegistrationCatalog"/>): required display
    /// name and category, the icon class, and the category index.
    /// </summary>
    public static void ConfigureCatalogColumns<T>(this EntityTypeBuilder<T> entity) where T : class, IRegistrationCatalog
    {
        entity.Property<string>(nameof(IRegistrationCatalog.DisplayName)).IsRequired().HasMaxLength(256);
        entity.Property<string>(nameof(IRegistrationCatalog.Category)).IsRequired().HasMaxLength(128);
        entity.HasIndex(nameof(IRegistrationCatalog.Category));
        entity.Property<string>(nameof(IRegistrationCatalog.IconClass)).HasMaxLength(128);
    }

    /// <summary>
    /// The columns a component registration table shares (<see cref="IRegistrationDescriptor"/>): the catalog
    /// columns plus the active index.
    /// </summary>
    public static void ConfigureRegistrationColumns<T>(this EntityTypeBuilder<T> entity) where T : class, IRegistrationDescriptor
    {
        entity.ConfigureCatalogColumns();
        entity.HasIndex(nameof(IRegistrationDescriptor.IsActive));
    }

    /// <summary>
    /// Excludes from migrations every table whose entity class <paramref name="owns"/> is false for. A migrations-only
    /// context names what is its own instead of what is not, so a table added by any other module or by the kernel
    /// never turns up in its next migration.
    /// </summary>
    public static void MigrateOnly(this ModelBuilder modelBuilder, Func<Type, bool> owns)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentNullException.ThrowIfNull(owns);
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => !owns(t.ClrType)))
            entityType.SetIsTableExcludedFromMigrations(true);
    }
}
