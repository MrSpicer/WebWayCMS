using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.EntityConfiguration;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>The catalog: tenants, sites, host names, cultures, settings, role permission rules (and which default rules were stored) and the Data Protection key ring. Always on the
/// main database. Migrates only the <see cref="TenantDTO"/> table; the kernel stream creates the other kernel tables.</summary>
public sealed class CatalogDbContext : DbContext, IDataProtectionKeyContext
{
    public const string HistoryTable = "__EFMigrationsHistory_Catalog";

    public CatalogDbContext(DbContextOptions<CatalogDbContext> options)
        : base(options)
    {
    }

    public DbSet<TenantDTO> Tenants => Set<TenantDTO>();
    public DbSet<SiteDTO> Sites => Set<SiteDTO>();
    public DbSet<SiteHostnameDTO> SiteHostnames => Set<SiteHostnameDTO>();
    public DbSet<SiteCultureDTO> SiteCultures => Set<SiteCultureDTO>();
    public DbSet<SiteSettingDTO> SiteSettings => Set<SiteSettingDTO>();
    public DbSet<PermissionRuleDTO> PermissionRules => Set<PermissionRuleDTO>();
    public DbSet<PermissionDefaultAppliedDTO> PermissionDefaultsApplied => Set<PermissionDefaultAppliedDTO>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new TenantDTOEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SiteHostnameDTOEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SiteCultureDTOEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SiteSettingDTOEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PermissionRuleDTOEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PermissionDefaultAppliedDTOEntityConfiguration());
        modelBuilder.Entity<SiteDTO>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Name).IsRequired().HasMaxLength(SiteDTO.NameMaxLength);
            entity.Property(e => e.PublicTheme).HasMaxLength(SiteDTO.ThemeNameMaxLength);
            entity.Property(e => e.AdminTheme).HasMaxLength(SiteDTO.ThemeNameMaxLength);
            entity.HasIndex(e => e.IsDefault).IsUnique().HasFilter("\"IsDefault\"").HasDatabaseName("UX_Sites_Default");
            entity.HasMany(e => e.Hostnames).WithOne().HasForeignKey(h => h.SiteId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Cultures).WithOne().HasForeignKey(c => c.SiteId).OnDelete(DeleteBehavior.Cascade);
            entity.ToTable("Sites");
        });
        modelBuilder.Entity<DataProtectionKey>().ToTable("DataProtectionKeys");
        modelBuilder.MigrateOnly(t => t == typeof(TenantDTO));
    }
}
