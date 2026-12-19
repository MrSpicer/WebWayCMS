using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class ContentActivityDTOEntityConfiguration : IEntityTypeConfiguration<ContentActivityDTO>
{
    internal const int UserIdMaxLength = 450;
    internal const int ContentTypeKeyMaxLength = 64;

    public void Configure(EntityTypeBuilder<ContentActivityDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedOnAdd();
        entity.Property(e => e.UserId).IsRequired().HasMaxLength(UserIdMaxLength);
        entity.Property(e => e.ContentTypeKey).IsRequired().HasMaxLength(ContentTypeKeyMaxLength);
        entity.Property(e => e.Culture).IsRequired().HasMaxLength(32);
        entity.Property(e => e.Segment).IsRequired().HasMaxLength(64);
        entity.HasIndex(e => new { e.NodeId, e.Id });
        entity.HasIndex(e => new { e.RootNodeId, e.Id });
        entity.HasIndex(e => e.OccurredUtc);
        entity.ToTable("ContentActivity");
    }
}
