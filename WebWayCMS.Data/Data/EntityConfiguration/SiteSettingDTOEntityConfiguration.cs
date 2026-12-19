using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class SiteSettingDTOEntityConfiguration : IEntityTypeConfiguration<SiteSettingDTO>
{
    public void Configure(EntityTypeBuilder<SiteSettingDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Key).IsRequired().HasMaxLength(256);
        entity.Property(e => e.Value).IsRequired();
        entity.HasIndex(e => new { e.Scope, e.ScopeId, e.Key }).IsUnique();
        entity.ToTable("SiteSettings");
    }
}
