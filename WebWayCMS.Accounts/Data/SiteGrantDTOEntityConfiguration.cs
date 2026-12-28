using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

[CmsEntityContext(typeof(AccountsDbContext))]
public sealed class SiteGrantDTOEntityConfiguration : IEntityTypeConfiguration<SiteGrantDTO>
{
    public void Configure(EntityTypeBuilder<SiteGrantDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
        entity.Property(e => e.RoleName).IsRequired().HasMaxLength(256);
        entity.HasIndex(e => new { e.UserId, e.RoleName, e.Scope, e.ScopeId }).IsUnique();
        // A system grant has no ScopeId, and the index above treats two nulls as different.
        entity.HasIndex(e => new { e.UserId, e.RoleName, e.Scope }).IsUnique().HasFilter("\"ScopeId\" IS NULL");
        entity.HasOne<IdentityUser>()
              .WithMany()
              .HasForeignKey(e => e.UserId)
              .OnDelete(DeleteBehavior.Cascade);
        entity.ToTable("SiteGrants");
    }
}
