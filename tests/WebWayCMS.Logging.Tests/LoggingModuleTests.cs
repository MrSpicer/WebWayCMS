using System.Reflection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Interfaces;
using WebWayCMS.Logging;
using WebWayCMS.Widgets.ViewComponents;

namespace WebWayCMS.Widgets.Tests;

[TestFixture]
public class LoggingModuleTests
{
    private static IWebWayCmsBuilder Builder(IServiceCollection services, CmsHostKinds kind = CmsHostKinds.Admin)
    {
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);
        cms.Configuration.Returns(new ConfigurationBuilder().Build());
        cms.HostKind.Returns(kind);
        return cms;
    }

    [Test]
    public void Assembly_DeclaresTheModule()
        => Assert.That(typeof(LoggingModule).Assembly.GetCustomAttributes<WebWayCmsModuleAttribute>().Select(a => a.ModuleType), Is.EqualTo(new[] { typeof(LoggingModule) }));

    [Test]
    public void Configure_NullBuilder_Throws()
        => Assert.That(() => new LoggingModule().Configure(null!), Throws.ArgumentNullException);

    [Test]
    public void Configure_AddsItsAssembly_AndItsWidgetAsRoutable()
    {
        var services = new ServiceCollection();
        var cms = Builder(services);

        new LoggingModule().Configure(cms);

        var widget = new LogViewerViewComponent(Substitute.For<ILogEntryStore>());
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(LogViewerViewComponent)).Returns(widget);
        var routable = services.Single(d => d.ServiceType == typeof(IRoutableViewComponent));
        Assert.Multiple(() =>
        {
            cms.Received(1).AddApplicationAssembly(typeof(LoggingModule).Assembly);
            Assert.That(services.Any(d => d.ServiceType == typeof(LogViewerViewComponent) && d.Lifetime == ServiceLifetime.Scoped));
            Assert.That(routable.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
            Assert.That(routable.ImplementationFactory!(provider), Is.SameAs(widget));
        });
    }

    [Test]
    public void Assembly_EmbedsTheLogsPageSeed()
        => Assert.That(typeof(LoggingModule).Assembly.GetManifestResourceNames(), Has.Some.EndsWith("logging-pages.contentseed.json"));
}
