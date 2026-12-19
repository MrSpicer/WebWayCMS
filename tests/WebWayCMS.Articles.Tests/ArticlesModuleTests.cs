using System.Reflection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Articles;
using WebWayCMS.Data.Services;
using WebWayCMS.Interfaces;
using WebWayCMS.Models.Article;
using WebWayCMS.Widgets.ViewComponents;

namespace WebWayCMS.Widgets.Tests;

[TestFixture]
public class ArticlesModuleTests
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
        => Assert.That(typeof(ArticlesModule).Assembly.GetCustomAttributes<WebWayCmsModuleAttribute>().Select(a => a.ModuleType), Is.EqualTo(new[] { typeof(ArticlesModule) }));

    [Test]
    public void Configure_NullBuilder_Throws()
        => Assert.That(() => new ArticlesModule().Configure(null!), Throws.ArgumentNullException);

    [Test]
    public void Configure_AddsItsAssembly_AndItsWidgetAsRoutable()
    {
        var services = new ServiceCollection();
        var cms = Builder(services);

        new ArticlesModule().Configure(cms);

        var widget = new ArticleViewComponent(Substitute.For<IArticleReader>(), Substitute.For<ICMSRouteService>());
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(ArticleViewComponent)).Returns(widget);
        var routable = services.Single(d => d.ServiceType == typeof(IRoutableViewComponent));
        Assert.Multiple(() =>
        {
            cms.Received(1).AddApplicationAssembly(typeof(ArticlesModule).Assembly);
            Assert.That(services.Any(d => d.ServiceType == typeof(ArticleViewComponent) && d.Lifetime == ServiceLifetime.Scoped));
            Assert.That(routable.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
            Assert.That(routable.ImplementationFactory!(provider), Is.SameAs(widget));
        });
    }
}
