using System.Reflection;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests;

/// <summary>
/// A host takes the modules it wants: every one must start with only what its package references, and the rest must
/// start without it. The Development container checks every registration when it is built, so a service a module takes
/// from one it does not reference fails here.
/// </summary>
[TestFixture]
public class ModuleCombinationTests
{
    private static IEnumerable<TestCaseData> Modules()
        => from module in ModuleClosure.AllModules
           from kind in new[] { CmsHostKinds.Admin, CmsHostKinds.Rendering }
           select new TestCaseData(module, kind).SetArgDisplayNames(module.GetName().Name!, kind.ToString());

    private static void Build(IEnumerable<Assembly> assemblies, CmsHostKinds kind)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p"
        });
        CmsHostSetup.AddCms(builder.Services, builder.Configuration, configure: null, kind, moduleAssemblies: assemblies);
        using var app = builder.Build();
        using var scope = app.Services.CreateScope();
    }

    [Test]
    public void TheMetapackage_BringsEveryModule()
    {
        Assert.That(ModuleClosure.AllModules, Has.Count.EqualTo(15));
    }

    [TestCase(CmsHostKinds.Rendering)]
    public void TheKernel_StartsWithoutModules(CmsHostKinds kind)
    {
        Assert.That(() => Build([], kind), Throws.Nothing);
    }

    [TestCaseSource(nameof(Modules))]
    public void AModule_StartsWithOnlyWhatItReferences(Assembly module, CmsHostKinds kind)
    {
        Assert.That(() => Build(ModuleClosure.Of(module), kind), Throws.Nothing);
    }

    [TestCaseSource(nameof(Modules))]
    public void TheRest_StartsWithoutTheModuleAndWhatNeedsIt(Assembly module, CmsHostKinds kind)
    {
        var rest = ModuleClosure.AllModules.Where(m => !ModuleClosure.Of(m).Contains(module));

        Assert.That(() => Build(rest, kind), Throws.Nothing);
    }
}
