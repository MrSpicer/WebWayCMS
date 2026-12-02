using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Hosting;

namespace WebWayCMS.Core.Tests.Hosting;

[TestFixture]
public class PublicUrlBuilderTests
{
    private static PublicUrlBuilder Builder(string? baseUrl, HttpContext? context)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(context);
        return new PublicUrlBuilder(Options.Create(new PublicUrlOptions { BaseUrl = baseUrl }), accessor);
    }

    private static DefaultHttpContext Request(string host, string pathBase = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        context.Request.Host = new HostString(host);
        context.Request.PathBase = pathBase;
        return context;
    }

    [Test]
    public void Absolute_WithABaseUrl_IgnoresTheRequestHost()
    {
        var builder = Builder("https://www.example.com/cms/", Request("evil.example", "/site"));

        Assert.Multiple(() =>
        {
            Assert.That(builder.Absolute("/Identity/Account/ResetPassword?code=c"),
                Is.EqualTo("https://www.example.com/cms/Identity/Account/ResetPassword?code=c"));
            Assert.That(builder.Absolute("mcp"), Is.EqualTo("https://www.example.com/cms/mcp"));
            Assert.That(builder.Absolute(""), Is.EqualTo("https://www.example.com/cms"));
        });
    }

    [Test]
    public void Absolute_WithABaseUrl_WorksOutsideARequest()
    {
        Assert.That(Builder("https://www.example.com", null).Absolute("/x"), Is.EqualTo("https://www.example.com/x"));
    }

    [Test]
    public void Absolute_WithoutABaseUrl_FallsBackToTheRequestOrigin()
    {
        var builder = Builder(null, Request("localhost:7046", "/site"));

        Assert.That(builder.Absolute("/x"), Is.EqualTo("https://localhost:7046/site/x"));
    }

    [Test]
    public void Absolute_WithoutABaseUrlOrRequest_Throws()
    {
        Assert.That(() => Builder(null, null).Absolute("/x"), Throws.InvalidOperationException);
    }

    [Test]
    public void AbsoluteFromRequestPath_StripsThePathBaseOnASegmentBoundary()
    {
        var builder = Builder("https://www.example.com", Request("evil.example", "/site"));

        Assert.Multiple(() =>
        {
            Assert.That(builder.AbsoluteFromRequestPath("/site/Identity/Account/ConfirmEmail?userId=u"),
                Is.EqualTo("https://www.example.com/Identity/Account/ConfirmEmail?userId=u"));
            Assert.That(builder.AbsoluteFromRequestPath("/SITE?x=1"), Is.EqualTo("https://www.example.com?x=1"));
            Assert.That(builder.AbsoluteFromRequestPath("/site"), Is.EqualTo("https://www.example.com"));
            Assert.That(builder.AbsoluteFromRequestPath("/sitemap"), Is.EqualTo("https://www.example.com/sitemap"),
                "a path that only starts with the same letters keeps them");
        });
    }

    [Test]
    public void AbsoluteFromRequestPath_WithoutAPathBaseOrRequest_KeepsThePath()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Builder("https://www.example.com", Request("evil.example")).AbsoluteFromRequestPath("/a"),
                Is.EqualTo("https://www.example.com/a"));
            Assert.That(Builder("https://www.example.com", null).AbsoluteFromRequestPath("/a"),
                Is.EqualTo("https://www.example.com/a"));
        });
    }

    [Test]
    public void Methods_RejectNull()
    {
        var builder = Builder("https://www.example.com", null);

        Assert.Multiple(() =>
        {
            Assert.That(() => builder.Absolute(null!), Throws.ArgumentNullException);
            Assert.That(() => builder.AbsoluteFromRequestPath(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();

        Assert.Multiple(() =>
        {
            Assert.That(() => new PublicUrlBuilder(null!, accessor), Throws.ArgumentNullException);
            Assert.That(() => new PublicUrlBuilder(Options.Create(new PublicUrlOptions()), null!), Throws.ArgumentNullException);
        });
    }
}
