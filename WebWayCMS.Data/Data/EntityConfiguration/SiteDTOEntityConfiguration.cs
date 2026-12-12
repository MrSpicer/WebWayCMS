using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class SiteDTOEntityConfiguration : IEntityTypeConfiguration<SiteDTO>
{
    public void Configure(EntityTypeBuilder<SiteDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedNever();
        entity.Property(e => e.Name).IsRequired().HasMaxLength(SiteDTO.NameMaxLength);

        // DB-enforced: at most one default site. Two hosts booting a fresh database at once race on it; the loser
        // re-reads the winner's site.
        entity.HasIndex(e => e.IsDefault)
              .IsUnique()
              .HasFilter("\"IsDefault\"")
              .HasDatabaseName("UX_Sites_Default");

        entity.HasMany(e => e.Hostnames)
              .WithOne()
              .HasForeignKey(h => h.SiteId)
              .OnDelete(DeleteBehavior.Cascade);

        // The default page layout's node: Restrict, so a layout that is a site's default can't be hard-deleted.
        entity.HasOne<ContentNode>()
              .WithMany()
              .HasForeignKey(e => e.DefaultPageLayoutNodeId)
              .OnDelete(DeleteBehavior.Restrict);

        entity.ToTable("Sites");
    }
}
