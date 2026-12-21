using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class PermissionDefaultAppliedDTOEntityConfiguration : IEntityTypeConfiguration<PermissionDefaultAppliedDTO>
{
    public void Configure(EntityTypeBuilder<PermissionDefaultAppliedDTO> entity)
    {
        entity.HasKey(e => e.Key);
        entity.Property(e => e.Key).HasMaxLength(PermissionDefaultAppliedDTO.KeyMaxLength);
        entity.ToTable("PermissionDefaultsApplied");
    }
}
