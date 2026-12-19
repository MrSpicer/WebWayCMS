using System.Reflection;

using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsModuleDiscoveryTests
{
    private static WebWayCmsBuilder NewBuilder()
        => new(new ServiceCollection(), new ConfigurationBuilder().Build());

    [Test]
    public void CandidateAssemblies_NoEntry_ReturnsLoadedDistinct()
    {
        var a = new FakeAssembly("A");

        var result = CmsModuleDiscovery.CandidateAssemblies(null, _ => throw new InvalidOperationException(), [a, a]);

        Assert.That(result, Is.EqualTo(new Assembly[] { a }));
    }

    [Test]
    public void CandidateAssemblies_LoadsTheEntryAssemblysApplicationParts()
    {
        var part = new FakeAssembly("Part");
        var loaded = new FakeAssembly("Loaded");
        var entry = new FakeAssembly("Entry", false, new ApplicationPartAttribute("Part"));
        var requested = new List<string?>();

        var result = CmsModuleDiscovery.CandidateAssemblies(entry, name =>
        {
            requested.Add(name.Name);
            return part;
        }, [loaded, part]);

        Assert.Multiple(() =>
        {
            Assert.That(requested, Is.EqualTo(new[] { "Part" }));
            Assert.That(result, Is.EqualTo(new Assembly[] { entry, part, loaded }));
        });
    }

    [Test]
    public void CandidateAssemblies_PartThatFailsToLoad_IsSkipped()
    {
        var entry = new FakeAssembly("Entry", false, new ApplicationPartAttribute("Missing"));

        var result = CmsModuleDiscovery.CandidateAssemblies(entry, _ => throw new FileNotFoundException(), []);

        Assert.That(result, Is.EqualTo(new Assembly[] { entry }));
    }

    [Test]
    public void CandidateAssemblies_ToolIsTheEntryAssembly_LoadsTheLoadedHostsApplicationParts()
    {
        // dotnet ef: the host is loaded, and only some of what it references is.
        var module = new FakeAssembly("Module");
        var tool = new FakeAssembly("ef");
        var host = new FakeAssembly("Host", false, new ApplicationPartAttribute("Module"));

        var result = CmsModuleDiscovery.CandidateAssemblies(tool, _ => module, [host]);

        Assert.That(result, Is.EqualTo(new Assembly[] { tool, host, module }));
    }

    [Test]
    public void CandidateAssemblies_UnreadableAssembly_IsStillACandidate()
    {
        var broken = new FakeAssembly("Broken", throwOnAttributes: true);

        var result = CmsModuleDiscovery.CandidateAssemblies(null, _ => throw new InvalidOperationException(), [broken]);

        Assert.That(result, Is.EqualTo(new Assembly[] { broken }));
    }

    [Test]
    public void ModuleTypes_OrdersByAssemblyThenTypeAndDeduplicates()
    {
        var b = new FakeAssembly("B", false, new WebWayCmsModuleAttribute(typeof(RecordingModule)));
        var a = new FakeAssembly("A", false,
            new WebWayCmsModuleAttribute(typeof(RecordingModule)), new WebWayCmsModuleAttribute(typeof(OtherModule)));

        var result = CmsModuleDiscovery.ModuleTypes([b, a, a]);

        Assert.That(result, Is.EqualTo(new[] { typeof(OtherModule), typeof(RecordingModule) }));
    }

    [Test]
    public void ModuleTypes_UnreadableAssembly_DeclaresNothing()
    {
        var broken = new FakeAssembly("Broken", throwOnAttributes: true);
        var ok = new FakeAssembly("Ok", false, new WebWayCmsModuleAttribute(typeof(OtherModule)));

        Assert.That(CmsModuleDiscovery.ModuleTypes([broken, ok]), Is.EqualTo(new[] { typeof(OtherModule) }));
    }

    [Test]
    public void Create_Module_ReturnsInstance()
        => Assert.That(CmsModuleDiscovery.Create(typeof(RecordingModule)), Is.InstanceOf<RecordingModule>());

    [TestCase(typeof(string))]
    [TestCase(typeof(AbstractModule))]
    public void Create_NotAConcreteModule_Throws(Type type)
        => Assert.That(() => CmsModuleDiscovery.Create(type),
            Throws.InvalidOperationException.With.Message.Contains("must be a concrete class implementing"));

    [Test]
    public void Create_NoParameterlessConstructor_Throws()
        => Assert.That(() => CmsModuleDiscovery.Create(typeof(NoDefaultCtorModule)),
            Throws.InvalidOperationException.With.Message.Contains("parameterless constructor"));

    [Test]
    public void Apply_NullBuilder_Throws()
        => Assert.That(() => CmsModuleDiscovery.Apply(null!, []), Throws.ArgumentNullException);

    [Test]
    public void Apply_AddsEachDeclaredModuleToTheBuilder()
    {
        var builder = Substitute.For<IWebWayCmsBuilder>();
        var asm = new FakeAssembly("A", false,
            new WebWayCmsModuleAttribute(typeof(OtherModule)), new WebWayCmsModuleAttribute(typeof(RecordingModule)));

        CmsModuleDiscovery.Apply(builder, [asm]);

        Received.InOrder(() =>
        {
            builder.AddModule(Arg.Is<IWebWayCmsModule>(m => m is OtherModule));
            builder.AddModule(Arg.Is<IWebWayCmsModule>(m => m is RecordingModule));
        });
    }

    [Test]
    public void Apply_RunningApp_DoesNotThrow()
    {
        // The test runner references no module; the real candidate scan (entry + parts + loaded) must still be safe.
        Assert.That(() => CmsModuleDiscovery.Apply(NewBuilder()), Throws.Nothing);
    }
}
