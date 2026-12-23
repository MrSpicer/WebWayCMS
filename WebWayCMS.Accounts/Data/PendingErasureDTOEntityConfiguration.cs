using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

[CmsEntityContext(typeof(AccountsDbContext))]
public sealed class PendingErasureDTOEntityConfiguration : IEntityTypeConfiguration<PendingErasureDTO>
{
    public void Configure(EntityTypeBuilder<PendingErasureDTO> entity)
    {
        entity.HasKey(e => e.UserId);
        entity.Property(e => e.UserId).IsRequired().HasMaxLength(450);
        entity.ToTable("PendingErasures");
    }
}
