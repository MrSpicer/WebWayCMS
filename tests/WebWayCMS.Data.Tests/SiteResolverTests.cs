using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteResolverTests
{
    private static readonly Guid DefaultSite = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private ISiteRegistry _registry = null!;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<ISiteRegistry>();
        _registry.DefaultSiteId.Returns(DefaultSite);
        _registry.FindHostname(Arg.Any<string>()).Returns((SiteHostnameInfo?)null);
    }

    private SiteResolver New(UnknownHostMode unknown = UnknownHostMode.DefaultSite)
        => new(_registry, Options.Create(new SiteOptions { UnknownHost = unknown }));

    private void Host(string name, SiteHostnameKind kind = SiteHostnameKind.Both)
        => _registry.FindHostname(name).Returns(new SiteHostnameInfo(Other, kind));

    [Test]
    public void Constructor_And_NullContext_Throw()
        => Assert.Multiple(() =>
        {
            Assert.That(() => new SiteResolver(null!, Options.Create(new SiteOptions())), Throws.ArgumentNullException);
            Assert.That(() => new SiteResolver(_registry, null!), Throws.ArgumentNullException);
            Assert.That(() => New().Resolve((HttpContext)null!), Throws.ArgumentNullException);
        });

    [TestCase("shop.example.com")]
    [TestCase("SHOP.example.com:8443")]
    [TestCase("shop.example.com.")]
    public void Resolve_KnownName_IgnoresCasePortAndTrailingDot(string host)
    {
        Host("shop.example.com");

        Assert.That(New().Resolve(new HostString(host)),
            Is.EqualTo(new SiteResolution(Other, SiteHostnameKind.Both, ServesAdmin: true, IsRefused: false)));
    }

    [Test]
    public void Resolve_NameStoredWithAPort_WinsOverTheBareName()
    {
        Host("localhost:5001", SiteHostnameKind.Admin);
        _registry.FindHostname("localhost").Returns(new SiteHostnameInfo(DefaultSite, SiteHostnameKind.Both));

        Assert.Multiple(() =>
        {
            Assert.That(New().Resolve(new HostString("localhost", 5001)).SiteId, Is.EqualTo(Other));
            Assert.That(New().Resolve(new HostString("localhost", 5002)).SiteId, Is.EqualTo(DefaultSite));
        });
    }

    [TestCase(SiteHostnameKind.Both, true)]
    [TestCase(SiteHostnameKind.Admin, true)]
    [TestCase(SiteHostnameKind.Public, false)]
    public void Resolve_Kind_SaysWhetherTheAdminAnswers(SiteHostnameKind kind, bool servesAdmin)
    {
        Host("a.example.com", kind);

        Assert.That(New().Resolve(new HostString("a.example.com")).ServesAdmin, Is.EqualTo(servesAdmin));
    }

    [TestCase(false, true)]
    [TestCase(true, false)]
    public void Resolve_UnknownName_ShowsTheDefaultSite_WithoutTheAdminOnceKindsAreUsed(bool kindsUsed, bool servesAdmin)
    {
        _registry.UsesHostnameKinds.Returns(kindsUsed);

        Assert.That(New().Resolve(new HostString("unknown.example.com")),
            Is.EqualTo(new SiteResolution(DefaultSite, null, servesAdmin, IsRefused: false)));
    }

    [TestCase("unknown.example.com:80")]
    [TestCase("")]
    public void Resolve_UnknownName_NotFoundMode_IsRefused(string host)
        => Assert.That(New(UnknownHostMode.NotFound).Resolve(new HostString(host)),
            Is.EqualTo(new SiteResolution(null, null, ServesAdmin: false, IsRefused: true)));

    [Test]
    public void Resolve_NoHost_ShowsTheDefaultSite()
        => Assert.That(New().Resolve(default(HostString)).SiteId, Is.EqualTo(DefaultSite));

    [Test]
    public void Resolve_Request_IsResolvedOnce()
    {
        Host("shop.example.com");
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("shop.example.com");
        var before = SiteResolution.Of(context);

        var first = New().Resolve(context);
        context.Request.Host = new HostString("other.example.com");

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Null);
            Assert.That(New().Resolve(context), Is.SameAs(first));
            Assert.That(SiteResolution.Of(context), Is.SameAs(first));
        });
    }
}
