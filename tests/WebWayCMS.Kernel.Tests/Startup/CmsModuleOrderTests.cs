using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsModuleOrderTests
{
    private static WebWayCmsBuilder NewBuilder(CmsHostKinds kind = CmsHostKinds.Admin)
        => new(new ServiceCollection(), new ConfigurationBuilder().Build(), kind);

    [Test]
    public void Sort_PutsEachModuleAfterTheOnesItDependsOn_ElseKeepsTheOrder()
    {
        var free = new OtherModule();
        var last = new ConfigurableModule<int> { DependsOn = [typeof(ConfigurableModule<string>), typeof(ConfigurableModule<long>)] };
        var middle = new ConfigurableModule<string> { DependsOn = [typeof(ConfigurableModule<long>)] };
        var first = new ConfigurableModule<long>();

        Assert.That(CmsModuleOrder.Sort([free, last, middle, first]), Is.EqualTo(new IWebWayCmsModule[] { free, first, middle, last }));
    }

    [Test]
    public void Sort_ADependencyNotInTheList_IsLeftForAddModule()
    {
        var module = new ConfigurableModule<int> { DependsOn = [typeof(OtherModule)] };

        Assert.That(CmsModuleOrder.Sort([module]), Is.EqualTo(new IWebWayCmsModule[] { module }));
    }

    [Test]
    public void Sort_ACycle_ThrowsNamingOnlyTheModulesInIt()
    {
        var entry = new ConfigurableModule<long> { DependsOn = [typeof(ConfigurableModule<int>)] };
        var a = new ConfigurableModule<int> { DependsOn = [typeof(ConfigurableModule<string>)] };
        var b = new ConfigurableModule<string> { DependsOn = [typeof(ConfigurableModule<int>)] };

        Assert.That(() => CmsModuleOrder.Sort([entry, a, b]), Throws.InvalidOperationException
            .With.Message.Contains("cycle").And.Message.Contains("System.Int32").And.Message.Contains("System.String")
            .And.Message.Not.Contains("System.Int64"));
    }

    [Test]
    public void AddModule_ForAnotherHostKind_IsSkipped()
    {
        var adminOnly = new ConfigurableModule<int> { HostKinds = CmsHostKinds.Admin };

        NewBuilder(CmsHostKinds.Rendering).AddModule(adminOnly);
        Assert.That(adminOnly.Configured, Is.Zero);

        NewBuilder(CmsHostKinds.Admin).AddModule(adminOnly);
        Assert.That(adminOnly.Configured, Is.EqualTo(1));
    }

    [Test]
    public void AddModule_DependencyMissing_ThrowsNamingBoth_AndConfiguresNothing()
    {
        var module = new ConfigurableModule<int> { DependsOn = [typeof(OtherModule)] };

        Assert.That(() => NewBuilder().AddModule(module), Throws.InvalidOperationException
            .With.Message.Contains(typeof(OtherModule).FullName!).And.Message.Contains("is not installed"));
        Assert.That(module.Configured, Is.Zero);
    }

    [Test]
    public void AddModule_DependencyForAnotherHostKind_SaysSo()
    {
        var builder = NewBuilder(CmsHostKinds.Rendering);
        builder.AddModule(new ConfigurableModule<int> { HostKinds = CmsHostKinds.Admin });

        Assert.That(() => builder.AddModule(new ConfigurableModule<string> { DependsOn = [typeof(ConfigurableModule<int>)] }),
            Throws.InvalidOperationException.With.Message.Contains("does not apply to this kind of host (Rendering)"));
    }

    [Test]
    public void AddModule_DependencyThatNeedsTheCatalog_OnAnIsolatedHost_SaysSo()
    {
        var isolated = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Tenancy:Mode"] = "Isolated" }).Build();
        var builder = new WebWayCmsBuilder(new ServiceCollection(), isolated, CmsHostKinds.Rendering);
        builder.AddModule(new ConfigurableModule<int> { NeedsCatalog = true });

        Assert.That(() => builder.AddModule(new ConfigurableModule<string> { DependsOn = [typeof(ConfigurableModule<int>)] }),
            Throws.InvalidOperationException.With.Message.Contains("does not apply to this kind of host (isolated)"));
    }

    [Test]
    public void AddModule_DependencyAdded_Configures()
    {
        var module = new ConfigurableModule<int> { DependsOn = [typeof(OtherModule)] };

        NewBuilder().AddModule<OtherModule>().AddModule(module);

        Assert.That(module.Configured, Is.EqualTo(1));
    }

    [Test]
    public void AModule_AppliesToEveryHostAndDependsOnNothing_ByDefault()
    {
        IWebWayCmsModule module = new OtherModule();

        Assert.Multiple(() =>
        {
            Assert.That(module.HostKinds, Is.EqualTo(CmsHostKinds.All));
            Assert.That(module.DependsOn, Is.Empty);
            Assert.That(module.NeedsCatalog, Is.False);
        });
    }
}
