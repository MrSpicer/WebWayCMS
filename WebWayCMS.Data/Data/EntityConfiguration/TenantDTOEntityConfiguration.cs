using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

[CmsEntityContext(typeof(CatalogDbContext))]
public sealed class TenantDTOEntityConfiguration : IEntityTypeConfiguration<TenantDTO>
{
    public void Configure(EntityTypeBuilder<TenantDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedNever();
        entity.Property(e => e.Name).IsRequired().HasMaxLength(256);
        entity.Property(e => e.ConnectionString);
        entity.HasIndex(e => e.IsDefault)
              .IsUnique()
              .HasFilter("\"IsDefault\"")
              .HasDatabaseName("UX_Tenants_Default");
        entity.ToTable("Tenants");
    }
}
