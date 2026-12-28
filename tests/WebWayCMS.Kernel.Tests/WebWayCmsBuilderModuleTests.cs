using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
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

    [Test]
    public void AddModule_ForTheOtherKindOfHost_IsSkipped_AndItsAssemblyIsRemembered()
    {
        var builder = new WebWayCmsBuilder(new ServiceCollection(), new ConfigurationBuilder().Build(), CmsHostKinds.Rendering);
        var module = Substitute.For<IWebWayCmsModule>();
        module.HostKinds.Returns(CmsHostKinds.Admin);

        builder.AddModule(module);

        module.DidNotReceive().Configure(Arg.Any<IWebWayCmsBuilder>());
        Assert.That(builder.SkippedAssemblies, Is.EqualTo(new[] { module.GetType().Assembly.GetName().Name }));
    }

    [TestCase("Isolated", true, false)]
    [TestCase("Isolated", false, true)]
    [TestCase("Catalog", true, true)]
    [TestCase(null, true, true)]
    public void AddModule_ThatNeedsTheCatalog_IsSkippedOnAnIsolatedHost(string? mode, bool needsCatalog, bool configured)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Tenancy:Mode"] = mode }).Build();
        var builder = new WebWayCmsBuilder(new ServiceCollection(), configuration, CmsHostKinds.Rendering);
        var module = Substitute.For<IWebWayCmsModule>();
        module.HostKinds.Returns(CmsHostKinds.All);
        module.NeedsCatalog.Returns(needsCatalog);

        builder.AddModule(module);

        module.Received(configured ? 1 : 0).Configure(Arg.Any<IWebWayCmsBuilder>());
        Assert.That(builder.SkippedAssemblies, Has.Count.EqualTo(configured ? 0 : 1));
    }

    [Test]
    public void AddMigrationsContext_WithoutADatabase_AddsNothing()
    {
        var services = new ServiceCollection();
        var builder = new WebWayCmsBuilder(services, new ConfigurationBuilder().Build(), withDatabase: false);

        builder.AddMigrationsContext<CmsDbContext>("__History");

        Assert.Multiple(() =>
        {
            Assert.That(services, Is.Empty);
            Assert.That(builder.MigrationContextTypes, Is.Empty);
        });
    }
}
