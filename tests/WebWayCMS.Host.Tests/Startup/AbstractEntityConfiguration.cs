using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>An abstract entity configuration, which EF's assembly scan (and the builder's check) skips.</summary>
public abstract class AbstractEntityConfiguration : IEntityTypeConfiguration<ScanEntity>
{
    public abstract void Configure(EntityTypeBuilder<ScanEntity> builder);
}
