using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class SiteCultureDTOEntityConfiguration : IEntityTypeConfiguration<SiteCultureDTO>
{
    public void Configure(EntityTypeBuilder<SiteCultureDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedNever();

        entity.HasOne<SiteDTO>()
              .WithMany(s => s.Cultures)
              .HasForeignKey(e => e.SiteId)
              .OnDelete(DeleteBehavior.Cascade);

        entity.Property(e => e.Culture).IsRequired().HasMaxLength(SiteCultureDTO.CultureMaxLength);

        entity.HasIndex(e => new { e.SiteId, e.Culture })
              .IsUnique()
              .HasDatabaseName("UX_SiteCultures_Site_Culture");

        // DB-enforced: one default culture per site.
        entity.HasIndex(e => e.SiteId)
              .IsUnique()
              .HasFilter("\"IsDefault\"")
              .HasDatabaseName("UX_SiteCultures_Default");

        entity.ToTable("SiteCultures");
    }
}
