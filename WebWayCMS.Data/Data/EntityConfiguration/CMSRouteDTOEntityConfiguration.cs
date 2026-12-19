using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class CMSRouteDTOEntityConfiguration : IEntityTypeConfiguration<CMSRouteDTO>
{
    public void Configure(EntityTypeBuilder<CMSRouteDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Pattern).IsRequired().HasMaxLength(512);
        entity.Property(e => e.Culture).IsRequired().HasMaxLength(CMSRouteDTO.CultureMaxLength);
        // A pattern is unique per site and culture: each site has its own paths, and the same path can serve each
        // language (or be a translation's URL).
        entity.HasIndex(e => new { e.SiteId, e.Culture, e.Pattern }).IsUnique();
        entity.Property(e => e.NavigationName).HasMaxLength(CMSRouteDTO.NavigationNameMaxLength);
        entity.Property(e => e.DefaultsJson).HasMaxLength(4000);
        entity.Property(e => e.ConstraintsJson).HasMaxLength(2000);
        entity.Property(e => e.DataTokensJson).HasMaxLength(2000);
        entity.HasIndex(e => e.OwningContentNodeId);
        entity.HasIndex(e => e.RouteNodeId);
        entity.HasOne<SiteDTO>()
              .WithMany()
              .HasForeignKey(e => e.SiteId)
              .OnDelete(DeleteBehavior.Restrict);
        entity.ToTable("CMSRoutes");
    }
}
