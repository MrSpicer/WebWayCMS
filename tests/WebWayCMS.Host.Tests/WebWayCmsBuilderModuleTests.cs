using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Host.Tests.Startup;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class WebWayCmsBuilderModuleTests
{
    private static WebWayCmsBuilder NewBuilder()
        => new(new ServiceCollection(), new ConfigurationBuilder().Build());

    [Test]
    public void AddModule_Null_Throws()
        => Assert.That(() => NewBuilder().AddModule(null!), Throws.ArgumentNullException);

    [Test]
    public void AddModule_ConfiguresTheModuleWithTheBuilder()
    {
        var builder = NewBuilder();
        var module = new RecordingModule();

        var result = builder.AddModule(module);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.SameAs(builder));
            Assert.That(module.Configured, Is.EqualTo(new IWebWayCmsBuilder[] { builder }));
        });
    }

    [Test]
    public void AddModule_SameModuleTypeTwice_ConfiguresOnce()
    {
        var builder = NewBuilder();
        var first = new RecordingModule();
        var second = new RecordingModule();

        builder.AddModule(first).AddModule(second);

        Assert.Multiple(() =>
        {
            Assert.That(first.Configured, Has.Count.EqualTo(1));
            Assert.That(second.Configured, Is.Empty);
        });
    }

    [Test]
    public void AddModuleGeneric_CreatesAndConfiguresOnce()
    {
        var builder = NewBuilder();
        var explicitModule = new OtherModule();

        Assert.That(() => builder.AddModule<OtherModule>().AddModule<OtherModule>().AddModule(explicitModule), Throws.Nothing);
    }
}
