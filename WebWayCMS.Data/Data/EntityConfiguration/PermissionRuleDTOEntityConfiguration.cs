using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class PermissionRuleDTOEntityConfiguration : IEntityTypeConfiguration<PermissionRuleDTO>
{
    public void Configure(EntityTypeBuilder<PermissionRuleDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedNever();
        entity.Property(e => e.RoleName).IsRequired().HasMaxLength(PermissionRuleDTO.RoleNameMaxLength);
        entity.Property(e => e.Permission).IsRequired().HasMaxLength(PermissionRuleDTO.PermissionMaxLength);
        entity.Property(e => e.TargetKey).HasMaxLength(PermissionRuleDTO.TargetKeyMaxLength);
        entity.Property(e => e.Culture).HasMaxLength(PermissionRuleDTO.CultureMaxLength);
        entity.Property(e => e.Segment).HasMaxLength(PermissionRuleDTO.SegmentMaxLength);
        entity.HasIndex(e => e.RoleName);
        entity.HasIndex(e => e.NodeId);
        entity.ToTable("PermissionRules");
    }
}
