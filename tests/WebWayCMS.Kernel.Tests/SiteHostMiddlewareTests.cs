using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class SiteHostMiddlewareTests
{
    private bool _reached;
    private ISiteResolver _resolver = null!;

    [SetUp]
    public void SetUp()
    {
        _reached = false;
        _resolver = Substitute.For<ISiteResolver>();
    }

    private static IOptions<AdminPathOptions> AdminPaths()
    {
        var options = new AdminPathOptions();
        options.Paths.Add("/agents");
        return Options.Create(options);
    }

    private SiteHostMiddleware New() => new(_ => { _reached = true; return Task.CompletedTask; }, _resolver, AdminPaths(),
        Options.Create(new CmsHealthCheckOptions()));

    private async Task<int> GetAsync(SiteResolution site, string path)
    {
        _resolver.Resolve(Arg.Any<HttpContext>()).Returns(site);
        var context = new DefaultHttpContext { Request = { Path = path } };
        await New().InvokeAsync(context);
        return context.Response.StatusCode;
    }

    private static SiteResolution Resolution(SiteHostnameKind kind) => new(Guid.NewGuid(), kind, kind != SiteHostnameKind.Public, false);

    [Test]
    public void Constructor_And_NullContext_Throw()
    {
        RequestDelegate next = _ => Task.CompletedTask;
        var health = Options.Create(new CmsHealthCheckOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new SiteHostMiddleware(null!, _resolver, AdminPaths(), health), Throws.ArgumentNullException);
            Assert.That(() => new SiteHostMiddleware(next, null!, AdminPaths(), health), Throws.ArgumentNullException);
            Assert.That(() => new SiteHostMiddleware(next, _resolver, null!, health), Throws.ArgumentNullException);
            Assert.That(() => new SiteHostMiddleware(next, _resolver, AdminPaths(), null!), Throws.ArgumentNullException);
            Assert.That(() => New().InvokeAsync(null!), Throws.ArgumentNullException);
        });
    }

    [TestCase("/wadmin")]
    [TestCase("/WAdmin/users")]
    [TestCase("//wadmin")]
    [TestCase("/_preview/x")]
    [TestCase("/Identity/Account/Login")]
    [TestCase("/api/x")]
    [TestCase("/mcp")]
    [TestCase("/agents")]
    [TestCase("/agents/x")]
    public async Task AdminPath_IsNotFoundOnAPublicName_AndServedOnTheOthers(string path)
    {
        Assert.That(await GetAsync(Resolution(SiteHostnameKind.Public), path), Is.EqualTo(404));
        Assert.That(_reached, Is.False);

        await GetAsync(Resolution(SiteHostnameKind.Admin), path);
        Assert.That(_reached, Is.True);
    }

    [TestCase("/")]
    [TestCase("")]
    [TestCase("/wadmin-news")]
    [TestCase("/agentsmith")]
    public async Task PublicPath_IsServedOnAPublicName(string path)
    {
        await GetAsync(Resolution(SiteHostnameKind.Public), path);

        Assert.That(_reached, Is.True);
    }

    [Test]
    public async Task RefusedName_IsNotFound_ButHealthChecksAnswer()
    {
        var refused = new SiteResolution(null, null, false, IsRefused: true);

        Assert.That(await GetAsync(refused, "/"), Is.EqualTo(404));
        Assert.That(_reached, Is.False);
        await GetAsync(refused, new CmsHealthCheckOptions().LivePath);
        Assert.That(_reached, Is.True);
    }

    [Test]
    public void AdminPathOptions_NoPath_IsNotAnAdminPath()
        => Assert.That(new AdminPathOptions().Covers(null), Is.False);
}
