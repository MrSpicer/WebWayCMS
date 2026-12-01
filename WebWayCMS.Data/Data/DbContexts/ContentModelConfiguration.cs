using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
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
    /// Marks every entity whose CLR type lives in the <c>WebWayCMS.Data</c> assembly, the
    /// ASP.NET Identity stores assembly or the Data Protection EF assembly (the key ring) as excluded from migrations. Used by
    /// <see cref="CmsExtensionDbContext{TSelf}"/> so a host's migrations-only context leaves the
    /// CMS-owned and Identity tables alone (the CMS migrates those itself, first) and only ever
    /// emits the tables the host contributed. Assembly-based rather than a hardcoded list, so it
    /// survives new CMS entities.
    /// </summary>
    public static void ExcludeCmsOwnedTablesFromMigrations(this ModelBuilder modelBuilder)
    {
        var cmsAssembly = typeof(ContentModelConfiguration).Assembly;
        var identityAssembly = typeof(IdentityUser).Assembly;
        var dataProtectionAssembly = typeof(DataProtectionKey).Assembly;

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;
            if (clrType.Assembly == cmsAssembly || clrType.Assembly == identityAssembly
                || clrType.Assembly == dataProtectionAssembly)
            {
                entityType.SetIsTableExcludedFromMigrations(true);
            }
        }
    }
}
