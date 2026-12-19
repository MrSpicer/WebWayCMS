using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class HostSiteContextTests
{
    private static readonly Guid RequestSite = Guid.NewGuid();
    private static readonly Guid ScopeSite = Guid.NewGuid();

    private IHttpContextAccessor _accessor = null!;
    private ISiteResolver _resolver = null!;
    private ISiteRegistry _registry = null!;
    private SiteScope _scope = null!;
    private HostSiteContext _context = null!;

    [SetUp]
    public void SetUp()
    {
        _accessor = Substitute.For<IHttpContextAccessor>();
        _accessor.HttpContext.Returns((HttpContext?)null);
        _resolver = Substitute.For<ISiteResolver>();
        _resolver.Resolve(Arg.Any<HttpContext>()).Returns(new SiteResolution(RequestSite, SiteHostnameKind.Both, true, false));
        _registry = Substitute.For<ISiteRegistry>();
        _scope = new SiteScope();
        _context = new HostSiteContext(_accessor, _resolver, _scope, _registry);
    }

    private sealed class BareSiteContext : ISiteContext
    {
        public Guid? SiteId => null;
    }

    [Test]
    public void Constructor_NullArguments_Throw()
        => Assert.Multiple(() =>
        {
            Assert.That(() => new HostSiteContext(null!, _resolver, _scope, _registry), Throws.ArgumentNullException);
            Assert.That(() => new HostSiteContext(_accessor, null!, _scope, _registry), Throws.ArgumentNullException);
            Assert.That(() => new HostSiteContext(_accessor, _resolver, null!, _registry), Throws.ArgumentNullException);
            Assert.That(() => new HostSiteContext(_accessor, _resolver, _scope, null!), Throws.ArgumentNullException);
        });

    [Test]
    public void SiteId_InARequest_IsTheHostNamesSite()
    {
        _accessor.HttpContext.Returns(new DefaultHttpContext());

        Assert.That(_context.SiteId, Is.EqualTo(RequestSite));
    }

    [Test]
    public void SiteId_InAScope_WinsOverTheRequest()
    {
        _accessor.HttpContext.Returns(new DefaultHttpContext());

        using (_scope.Use(ScopeSite))
            Assert.That(_context.SiteId, Is.EqualTo(ScopeSite));
        using (_scope.UseNoSite())
            Assert.That(_context.SiteId, Is.Null);
    }

    [Test]
    public void SiteId_WithNeither_FailsClosed()
        => Assert.Multiple(() =>
        {
            Assert.That(() => _context.SiteId, Throws.InvalidOperationException.With.Message.EqualTo(HostSiteContext.NoSiteError));
            Assert.That(() => _context.Cultures, Throws.InvalidOperationException);
        });

    [Test]
    public void Cultures_AreTheCurrentSites()
    {
        var cultures = new[] { new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr", false, 1) };
        _registry.CulturesOf(ScopeSite).Returns(cultures);

        using var _ = _scope.Use(ScopeSite);

        Assert.That(_context.Cultures, Is.SameAs(cultures));
    }

    [Test]
    public void ISiteContext_DefaultCultures_IsEmpty()
        => Assert.That(((ISiteContext)new BareSiteContext()).Cultures, Is.Empty);
}
