using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class ContentSeedRecordDTOEntityConfiguration : IEntityTypeConfiguration<ContentSeedRecordDTO>
{
    public void Configure(EntityTypeBuilder<ContentSeedRecordDTO> entity)
    {
        // One ledger row per (seed id, variant): a translation is tracked separately from the default item.
        entity.HasKey(e => new { e.SeedId, e.Culture, e.Segment });
        entity.Property(e => e.SeedId).ValueGeneratedNever();
        entity.Property(e => e.Culture).IsRequired().HasMaxLength(32).HasDefaultValue(string.Empty);
        entity.Property(e => e.Segment).IsRequired().HasMaxLength(128).HasDefaultValue(string.Empty);
        entity.Property(e => e.ContentTypeKey).IsRequired().HasMaxLength(128);
        entity.Property(e => e.ContentHash).IsRequired().HasMaxLength(64);
        entity.Property(e => e.Source).IsRequired().HasMaxLength(2048);
        entity.HasIndex(e => e.NodeId);
        entity.ToTable("ContentSeedRecords");
    }
}
