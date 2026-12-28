using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Hosting;

namespace WebWayCMS.Core.Tests.Hosting;

[TestFixture]
public class PublicUrlSiteSettingsTests
{
    private static IHttpContextAccessor Accessor(HttpContext? context = null)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(context);
        return accessor;
    }

    private static DefaultHttpContext Request(string host = "request.example")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString(host);
        return context;
    }

    [Test]
    public void Origin_UsesSiteSetting_WhenValid_ElseFallsThrough()
    {
        var settings = Substitute.For<ISiteSettings>();
        settings.Get("PublicUrl:BaseUrl").Returns("https://site.example/");
        var builder = new PublicUrlBuilder(Options.Create(new PublicUrlOptions()), Accessor(Request()), settings);
        Assert.That(builder.Absolute("/x"), Is.EqualTo("https://site.example/x"));

        settings.Get("PublicUrl:BaseUrl").Returns("not a url");
        Assert.That(builder.Absolute("/x"), Is.EqualTo("https://request.example/x"));
    }

    [Test]
    public void Origin_FallsBackToTheSitesPrimaryHost_OrTheRequest()
    {
        var site = Guid.NewGuid();
        var settings = Substitute.For<ISiteSettings>();
        settings.Get("PublicUrl:BaseUrl").Returns((string?)null);
        var siteContext = Substitute.For<ISiteContext>();
        siteContext.SiteId.Returns(site);
        var registry = Substitute.For<ISiteRegistry>();
        registry.PrimaryHostname(site).Returns("primary.example");

        var builder = new PublicUrlBuilder(Options.Create(new PublicUrlOptions()), Accessor(), settings, siteContext, registry);
        Assert.That(builder.Absolute("/x"), Is.EqualTo("https://primary.example/x"));

        siteContext.SiteId.Returns(_ => throw new InvalidOperationException("no site"));
        Assert.That(new PublicUrlBuilder(Options.Create(new PublicUrlOptions()), Accessor(Request()), settings, siteContext, registry)
            .Absolute("/x"), Is.EqualTo("https://request.example/x"));
    }

    [TestCase("Production", false)]
    [TestCase("Development", true)]
    public void WithNoAddressAtAll_TheRequestsHostIsUsedInDevelopmentOnly(string environmentName, bool allowed)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        var builder = new PublicUrlBuilder(Options.Create(new PublicUrlOptions()), Accessor(Request("evil.example")), environment: environment);

        if (allowed)
            Assert.That(builder.Absolute("/reset"), Is.EqualTo("https://evil.example/reset"));
        else
            Assert.That(() => builder.Absolute("/reset"), Throws.InvalidOperationException.With.Message.Contains("PublicUrl:BaseUrl"));
    }
}
