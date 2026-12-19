using System.Reflection;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Interfaces;
using WebWayCMS.Models.Article;
using WebWayCMS.Widgets.ViewComponents;

namespace WebWayCMS.Widgets.Tests;

[TestFixture]
public class WidgetsModuleTests
{
    [Test]
    public void Assembly_DeclaresWidgetsModule()
    {
        var declared = typeof(WidgetsModule).Assembly.GetCustomAttributes<WebWayCmsModuleAttribute>();

        Assert.That(declared.Select(a => a.ModuleType), Is.EqualTo(new[] { typeof(WidgetsModule) }));
    }

    [Test]
    public void Configure_NullBuilder_Throws()
        => Assert.That(() => new WidgetsModule().Configure(null!), Throws.ArgumentNullException);

    [Test]
    public void Configure_AddsTheWidgetsAssembly()
    {
        var cms = Builder(new ServiceCollection());

        new WidgetsModule().Configure(cms);

        cms.Received(1).AddApplicationAssembly(typeof(WidgetsModule).Assembly);
    }

    [Test]
    public void Configure_RegistersTheArticleWidgetAsRoutable()
    {
        var services = new ServiceCollection();

        new WidgetsModule().Configure(Builder(services));

        var (article, _, routables) = ResolveRoutables(services);
        Assert.Multiple(() =>
        {
            Assert.That(services.Any(d => d.ServiceType == typeof(ArticleViewComponent) && d.Lifetime == ServiceLifetime.Scoped));
            Assert.That(routables, Does.Contain(article));
        });
    }

    [Test]
    public void Configure_RegistersTheLogViewerWidgetAsRoutable()
    {
        var services = new ServiceCollection();

        new WidgetsModule().Configure(Builder(services));

        var (_, logViewer, routables) = ResolveRoutables(services);
        Assert.Multiple(() =>
        {
            Assert.That(services.Any(d => d.ServiceType == typeof(LogViewerViewComponent) && d.Lifetime == ServiceLifetime.Scoped));
            Assert.That(routables, Does.Contain(logViewer));
        });
    }

    [Test]
    public void Configure_AddsTheWidgetsSeedAssembly()
    {
        var cms = Builder(new ServiceCollection());

        new WidgetsModule().Configure(cms);

        cms.Received(1).AddContentSeedAssembly(typeof(WidgetsModule).Assembly);
    }

    [Test]
    public void Assembly_EmbedsTheLogsPageSeed()
    {
        var resources = typeof(WidgetsModule).Assembly.GetManifestResourceNames();

        Assert.That(resources, Has.Some.EndsWith("widgets-pages.contentseed.json"));
    }

    /// <summary>Resolves every <see cref="IRoutableViewComponent"/> registration (all scoped) against stub widgets.</summary>
    private static (ArticleViewComponent Article, LogViewerViewComponent LogViewer, IReadOnlyList<object> Routables) ResolveRoutables(IServiceCollection services)
    {
        var article = new ArticleViewComponent(Substitute.For<IArticleReader>(), Substitute.For<ICMSRouteService>());
        var logViewer = new LogViewerViewComponent(Substitute.For<ILogEntryStore>());
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(ArticleViewComponent)).Returns(article);
        provider.GetService(typeof(LogViewerViewComponent)).Returns(logViewer);

        var registrations = services.Where(d => d.ServiceType == typeof(IRoutableViewComponent)).ToList();
        Assert.That(registrations.Select(d => d.Lifetime), Is.All.EqualTo(ServiceLifetime.Scoped));
        return (article, logViewer, registrations.Select(d => d.ImplementationFactory!(provider)).ToList());
    }

    private static IWebWayCmsBuilder Builder(IServiceCollection services)
    {
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);
        return cms;
    }
}
