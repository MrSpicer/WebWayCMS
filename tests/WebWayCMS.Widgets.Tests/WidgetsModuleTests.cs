using System.Reflection;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services;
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

        Assert.Multiple(() =>
        {
            Assert.That(services.Any(d => d.ServiceType == typeof(ArticleViewComponent) && d.Lifetime == ServiceLifetime.Scoped));
            var routable = services.Single(d => d.ServiceType == typeof(IRoutableViewComponent));
            Assert.That(routable.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));

            var article = new ArticleViewComponent(Substitute.For<IArticleModel>(), Substitute.For<ICMSRouteService>());
            var provider = Substitute.For<IServiceProvider>();
            provider.GetService(typeof(ArticleViewComponent)).Returns(article);
            Assert.That(routable.ImplementationFactory!(provider), Is.SameAs(article));
        });
    }

    private static IWebWayCmsBuilder Builder(IServiceCollection services)
    {
        var cms = Substitute.For<IWebWayCmsBuilder>();
        cms.Services.Returns(services);
        return cms;
    }
}
