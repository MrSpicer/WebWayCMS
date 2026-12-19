using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsHostSetupTests
{
    [Test]
    public void AddCms_ModuleAssembliesGiven_LooksForModulesInThem()
    {
        // A module that can't be created stops the startup by name, which shows that its assembly was looked at.
        var assembly = new FakeAssembly("Given", false, new WebWayCmsModuleAttribute(typeof(NoDefaultCtorModule)));

        Assert.That(() => AddCms(assembly), Throws.InvalidOperationException.With.Message.Contains(nameof(NoDefaultCtorModule)));
    }

    [Test]
    public void AddCms_ModuleAssembliesWithoutModules_AddsTheKernel()
    {
        var services = AddCms(new FakeAssembly("Empty"));

        Assert.That(services.Any(s => s.ServiceType == typeof(CmsDeploymentOptions)), Is.True);
    }

    private static IServiceCollection AddCms(params System.Reflection.Assembly[] moduleAssemblies)
        => CmsHostSetup.AddCms(new ServiceCollection(), new ConfigurationBuilder().Build(), configure: null,
            CmsHostKinds.Rendering, withDatabase: false, moduleAssemblies);
}
