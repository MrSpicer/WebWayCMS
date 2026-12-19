using System.Reflection;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Host.Tests.Startup;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class WebWayCmsBuilderEntityScanTests
{
    private sealed class HostDto
    {
        public int Id { get; set; }
    }

    private sealed class HostDtoEntityConfiguration : IEntityTypeConfiguration<HostDto>
    {
        public void Configure(EntityTypeBuilder<HostDto> entity) => entity.ToTable("HostDtos");
    }

    [Test]
    public void AddApplicationAssembly_NoEntityConfigurations_AddsAssemblyButNoModelExtension()
    {
        var services = new ServiceCollection();
        var builder = new WebWayCmsBuilder(services, new ConfigurationBuilder().Build());
        var assembly = typeof(string).Assembly;

        builder.AddApplicationAssembly(assembly);

        Assert.Multiple(() =>
        {
            Assert.That(builder.Assemblies, Is.EqualTo(new[] { assembly }));
            Assert.That(services.Any(d => d.ServiceType == typeof(ICmsModelExtension)), Is.False);
        });
    }

    [Test]
    public void HasEntityConfigurations_AssemblyWithOne_IsTrue()
        => Assert.That(WebWayCmsBuilder.HasEntityConfigurations(typeof(WebWayCmsBuilderEntityScanTests).Assembly), Is.True);

    [Test]
    public void HasEntityConfigurations_AbstractOrOpenGenericOnly_IsFalse()
    {
        var assembly = new FakeAssembly("Fake") { Types = () => [typeof(AbstractEntityConfiguration), typeof(OpenEntityConfiguration<>), typeof(OtherModule)] };

        Assert.That(WebWayCmsBuilder.HasEntityConfigurations(assembly), Is.False);
    }

    [Test]
    public void HasEntityConfigurations_PartiallyLoadable_ChecksTheLoadedTypes()
    {
        var assembly = new FakeAssembly("Fake")
        {
            Types = () => throw new ReflectionTypeLoadException([null, typeof(HostDtoEntityConfiguration)], [new FileNotFoundException()]),
        };

        Assert.That(WebWayCmsBuilder.HasEntityConfigurations(assembly), Is.True);
    }
}
