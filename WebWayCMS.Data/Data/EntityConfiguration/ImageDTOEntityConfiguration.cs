using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class ImageDTOEntityConfiguration : IEntityTypeConfiguration<ImageDTO>
{
    public void Configure(EntityTypeBuilder<ImageDTO> entity)
    {
        entity.ConfigureContentLink();
        // Same type as MediaBlobs.Hash (character(64)), which the foreign key below requires.
        entity.Property(e => e.BlobHash).IsRequired().HasMaxLength(64).IsFixedLength();
        entity.Property(e => e.AltText).IsRequired().HasMaxLength(500);
        entity.Property(e => e.Caption).HasMaxLength(1000);
        entity.HasIndex(e => e.BlobHash);
        // The database refuses a media delete while any image version names the blob, and an image save
        // naming a blob that is gone, so the two never interleave into an image pointing at nothing.
        entity.HasOne<MediaBlobDTO>()
            .WithMany()
            .HasForeignKey(e => e.BlobHash)
            .HasPrincipalKey(b => b.Hash)
            .OnDelete(DeleteBehavior.Restrict);
        entity.ToTable("Images");
    }
}
