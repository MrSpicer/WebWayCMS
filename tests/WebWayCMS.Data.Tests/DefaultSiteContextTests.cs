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
}
