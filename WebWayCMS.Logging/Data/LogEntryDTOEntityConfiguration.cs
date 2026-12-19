using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

[CmsEntityContext(typeof(LoggingDbContext))]
public sealed class LogEntryDTOEntityConfiguration : IEntityTypeConfiguration<LogEntryDTO>
{
    internal const int LevelMaxLength = 16;
    internal const int CategoryMaxLength = 512;
    internal const int RequestPathMaxLength = 2048;
    internal const int TraceIdMaxLength = 64;
    internal const int MachineNameMaxLength = 256;

    public void Configure(EntityTypeBuilder<LogEntryDTO> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedOnAdd();
        entity.Property(e => e.Level).IsRequired().HasMaxLength(LevelMaxLength);
        entity.Property(e => e.Message).IsRequired();
        entity.Property(e => e.Category).HasMaxLength(CategoryMaxLength);
        entity.Property(e => e.RequestPath).HasMaxLength(RequestPathMaxLength);
        entity.Property(e => e.TraceId).HasMaxLength(TraceIdMaxLength);
        entity.Property(e => e.MachineName).HasMaxLength(MachineNameMaxLength);
        entity.HasIndex(e => e.TimestampUtc);
        entity.HasIndex(e => new { e.TenantId, e.SiteId, e.TimestampUtc });
        entity.HasIndex(e => new { e.LevelValue, e.TimestampUtc });
        entity.ToTable("LogEntries");
    }
}
