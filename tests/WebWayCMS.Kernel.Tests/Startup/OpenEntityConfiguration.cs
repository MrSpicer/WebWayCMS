using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>An open generic entity configuration, which EF's assembly scan (and the builder's check) skips.</summary>
public sealed class OpenEntityConfiguration<T> : IEntityTypeConfiguration<T> where T : class
{
    public void Configure(EntityTypeBuilder<T> builder)
    {
    }
}
