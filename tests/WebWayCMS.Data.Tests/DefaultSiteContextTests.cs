using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class DefaultSiteContextTests
{
    [Test]
    public void Constructor_NullRegistry_Throws()
        => Assert.That(() => new DefaultSiteContext(null!), Throws.ArgumentNullException);

    [Test]
    public void SiteId_IsTheRegistrysDefaultSite()
    {
        var site = Guid.NewGuid();
        var registry = Substitute.For<ISiteRegistry>();
        registry.DefaultSiteId.Returns(site);

        Assert.That(new DefaultSiteContext(registry).SiteId, Is.EqualTo(site));
    }

    [Test]
    public void Cultures_IsTheRegistrysCultures()
    {
        var cultures = new[] { new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr", false, 1) };
        var registry = Substitute.For<ISiteRegistry>();
        registry.Cultures.Returns(cultures);

        Assert.That(new DefaultSiteContext(registry).Cultures, Is.SameAs(cultures));
    }

    private sealed class BareSiteContext : ISiteContext
    {
        public Guid? SiteId => null;
    }

    [Test]
    public void ISiteContext_DefaultCultures_IsEmpty()
        => Assert.That(((ISiteContext)new BareSiteContext()).Cultures, Is.Empty);
}
