using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class EditorPresenceDTOEntityConfiguration : IEntityTypeConfiguration<EditorPresenceDTO>
{
    internal const int UserIdMaxLength = 450;
    internal const int ContentTypeKeyMaxLength = 64;

    public void Configure(EntityTypeBuilder<EditorPresenceDTO> entity)
    {
        entity.HasKey(e => e.SessionId);
        entity.Property(e => e.SessionId).ValueGeneratedNever();
        entity.Property(e => e.UserId).IsRequired().HasMaxLength(UserIdMaxLength);
        entity.Property(e => e.ContentTypeKey).IsRequired().HasMaxLength(ContentTypeKeyMaxLength);
        entity.HasIndex(e => e.NodeId);
        entity.HasIndex(e => e.RootNodeId);
        entity.HasIndex(e => e.LastSeenUtc);
        entity.ToTable("EditorPresence");
    }
}
