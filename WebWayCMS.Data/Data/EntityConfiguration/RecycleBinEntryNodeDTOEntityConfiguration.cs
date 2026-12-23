using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class RecycleBinEntryNodeDTOEntityConfiguration : IEntityTypeConfiguration<RecycleBinEntryNodeDTO>
{
    public void Configure(EntityTypeBuilder<RecycleBinEntryNodeDTO> entity)
    {
        entity.HasKey(e => new { e.EntryId, e.NodeId });
        // A purge deletes the nodes, and their membership goes with them.
        entity.HasOne<ContentNode>().WithMany().HasForeignKey(e => e.NodeId).OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(e => e.NodeId);
        entity.ToTable("RecycleBinEntryNodes");
    }
}
