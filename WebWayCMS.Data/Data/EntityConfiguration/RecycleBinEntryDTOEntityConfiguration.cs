using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class RecycleBinEntryDTOEntityConfiguration : IEntityTypeConfiguration<RecycleBinEntryDTO>
{
    public void Configure(EntityTypeBuilder<RecycleBinEntryDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedNever();
        entity.Property(e => e.ContentTypeKey).IsRequired().HasMaxLength(128);
        entity.Property(e => e.Title).IsRequired().HasMaxLength(512);
        entity.Property(e => e.Culture).HasMaxLength(32);
        entity.Property(e => e.Segment).HasMaxLength(64);
        entity.HasMany(e => e.Members).WithOne().HasForeignKey(m => m.EntryId).OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(e => new { e.SiteId, e.DeletedUtc });
        entity.HasIndex(e => e.NodeId);
        entity.ToTable("RecycleBinEntries");
    }
}
