using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

// No foreign keys to nodes or versions: on a host that no longer installs page history its rows stay, and a key would
// block deleting the content they name. PageHistoryVersionHook keeps the rows right while it is installed.
public sealed class PageSetSnapshotEntityConfiguration : IEntityTypeConfiguration<PageSetSnapshot>
{
    public void Configure(EntityTypeBuilder<PageSetSnapshot> entity)
    {
        entity.HasKey(e => e.Id);
        entity.ToTable("PageSetSnapshots");

        entity.HasMany(e => e.Items)
              .WithOne()
              .HasForeignKey(i => i.SnapshotId)
              .OnDelete(DeleteBehavior.Cascade);

        entity.Property(e => e.Culture).IsRequired().HasMaxLength(32);
        entity.Property(e => e.Segment).IsRequired().HasMaxLength(64);
        entity.Property(e => e.Note).HasMaxLength(500);
        entity.Property(e => e.StateHash).IsRequired().HasMaxLength(64);

        entity.HasIndex(e => new { e.PageNodeId, e.Culture, e.Segment, e.CreatedUtc });
        entity.HasIndex(e => new { e.PageNodeId, e.Culture, e.Segment, e.Kind, e.CreatedUtc });
        entity.HasIndex(e => e.PageVersionId);
    }
}
