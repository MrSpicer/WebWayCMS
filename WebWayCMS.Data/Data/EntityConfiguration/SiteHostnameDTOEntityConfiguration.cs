using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class SiteHostnameDTOEntityConfiguration : IEntityTypeConfiguration<SiteHostnameDTO>
{
    public void Configure(EntityTypeBuilder<SiteHostnameDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Hostname).IsRequired().HasMaxLength(SiteHostnameDTO.HostnameMaxLength);

        // A host name belongs to one site, so a request's host can only ever resolve to one.
        entity.HasIndex(e => e.Hostname).IsUnique();

        entity.ToTable("SiteHostnames");
    }
}
