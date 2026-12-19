using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Caching;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms;
using WebWayCMS.Pages;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class TenantCachingAndHostTests
{
    [Test]
    public async Task OutputPolicy_UsesPerTenantTagAndGeneration()
    {
        var generation = new CmsCacheGeneration();
        var site = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var siteContext = Substitute.For<ISiteContext>();
        siteContext.SiteId.Returns(site);
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantOfSite(site).Returns(tenant);
        sites.DefaultTenantId.Returns(Guid.NewGuid());
        var policy = new CmsPublicOutputCachePolicy(generation, Options.Create(new CacheOptions()),
            Options.Create(new UncachedPathOptions()), null, siteContext, sites);
        var http = new DefaultHttpContext { Request = { Path = "/", Method = "GET" } };
        http.RequestServices = new ServiceCollection()
            .AddSingleton<WebWayCMS.Data.Services.Variants.IContentVariantResolver>(new WebWayCMS.Data.Services.Variants.DefaultContentVariantResolver())
            .BuildServiceProvider();
        var context = new OutputCacheContext { HttpContext = http };

        await policy.CacheRequestAsync(context);

        Assert.Multiple(async () =>
        {
            Assert.That(context.Tags, Does.Contain($"{CmsPublicOutputCachePolicy.Tag}:{tenant}"));
            Assert.That(context.CacheVaryByRules.VaryByValues["gen"], Is.EqualTo(generation.KeyFor(tenant)));
            await policy.ServeResponseAsync(context);
            Assert.That(context.AllowCacheStorage, Is.True);
        });
    }

    [Test]
    public async Task CacheInvalidation_TenantOverload_EvictsTenantTags()
    {
        var generation = new CmsCacheGeneration();
        var output = Substitute.For<IOutputCacheStore>();
        var data = Substitute.For<HybridCache>();
        var invalidation = new CmsCacheInvalidation(generation, output, data,
            Substitute.For<WebWayCMS.Data.Services.ICMSRouteRegistry>(), Substitute.For<IWidgetRegistry>(),
            Substitute.For<IPageControllerRegistry>(), Substitute.For<IFormComponentRegistry>());
        var tenant = Guid.NewGuid();

        await invalidation.InvalidateAsync(1, tenant);

        await output.Received(1).EvictByTagAsync($"{CmsPublicOutputCachePolicy.Tag}:{tenant}", default);
        await data.Received(1).RemoveByTagAsync($"{HybridContentReadCache.Tag}:{tenant}", default);
    }

    [Test]
    public async Task SiteHostMiddleware_UnavailableTenant_Answers503()
    {
        var site = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        var resolver = Substitute.For<ISiteResolver>();
        resolver.Resolve(Arg.Any<HttpContext>()).Returns(new SiteResolution(site, SiteHostnameKind.Both, true, false));
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantOfSite(site).Returns(tenant);
        sites.TenantIds.Returns([]);
        var reached = false;
        var middleware = new SiteHostMiddleware(_ => { reached = true; return Task.CompletedTask; }, resolver,
            Options.Create(new AdminPathOptions()), Options.Create(new CmsHealthCheckOptions()), sites);

        var context = new DefaultHttpContext { Request = { Path = "/" } };
        await middleware.InvokeAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(context.Response.StatusCode, Is.EqualTo(503));
            Assert.That(reached, Is.False);
        });
    }
}
