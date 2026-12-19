using System.Reflection;

using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class EntityContextTests
{
    [Test]
    public void ForEveryContext_NamesTheContextsTheConfigurationsBelongTo()
    {
        var contexts = AssemblyModelExtension.ForEveryContext(Assembly.GetExecutingAssembly()).Select(e => e.ContextType);

        Assert.Multiple(() =>
        {
            Assert.That(contexts, Is.EquivalentTo(new[] { typeof(CmsDbContext), typeof(OtherContext) }));
            Assert.That(AssemblyModelExtension.ForEveryContext(typeof(object).Assembly), Is.Empty);
            Assert.That(() => AssemblyModelExtension.ForEveryContext(null!).ToList(), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void NullArguments_Throw() => Assert.Multiple(() =>
    {
        Assert.That(() => new CmsEntityContextAttribute(null!), Throws.ArgumentNullException);
        Assert.That(() => ContentModelConfiguration.MigrateOnly(null!, _ => true), Throws.ArgumentNullException);
        Assert.That(() => new ModelBuilder().MigrateOnly(null!), Throws.ArgumentNullException);
    });

    private sealed class OtherContext : DbContext;

    private sealed class OtherEntity
    {
        public int Id { get; set; }
    }

    [CmsEntityContext(typeof(OtherContext))]
    private sealed class OtherEntityConfiguration : IEntityTypeConfiguration<OtherEntity>
    {
        public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<OtherEntity> entity) => entity.ToTable("Others");
    }
}
