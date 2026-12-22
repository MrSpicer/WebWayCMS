using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Mapping;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;
using WebWayCMS.Services;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// Covers defensive guards on internal types that are pre-empted by their public callers.
/// Reachable here via InternalsVisibleTo.
/// </summary>
[TestFixture]
public class CoreInternalsTests
{
    [Test]
    public void Mapper_NullMaps_Throws()
    {
        Assert.That(() => new Mapper(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void PageRegistryHandler_NullViewDiscovery_Throws()
    {
        var registry = RegistrySubstitutes.PageControllers();

        Assert.That(() => new PageRegistryHandler(registry, null!), Throws.ArgumentNullException);
    }

    [Test]
    public void RegistryHandlers_NameTheContentTypeTheirEntriesAreTheComponentOf()
    {
        var pages = new PageRegistryHandler(RegistrySubstitutes.PageControllers(), Substitute.For<IViewDiscoveryService>());
        var widgets = new ContentZoneRegistryHandler(Substitute.For<IWidgetRegistry>(), Substitute.For<IViewDiscoveryService>());

        Assert.Multiple(() =>
        {
            Assert.That(pages.ItemContentType, Is.EqualTo("pages"));
            Assert.That(widgets.ItemContentType, Is.EqualTo("contentzoneitems"));
        });
    }

    [Test]
    public void PageRegistryHandler_ConstructsWithValidArguments()
    {
        Assert.That(() => new PageRegistryHandler(
            RegistrySubstitutes.PageControllers(),
            Substitute.For<IViewDiscoveryService>()), Throws.Nothing);
    }
}