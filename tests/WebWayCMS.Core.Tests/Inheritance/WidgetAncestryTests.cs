using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Pages;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.Core.Tests.Inheritance;

[TestFixture]
public class WidgetAncestryTests
{
    private IContentRelations _relations = null!;
    private IContentStore<ContentZoneItemDTO> _items = null!;
    private IContentStore<PageDTO> _pages = null!;
    private IWidgetRegistry _widgets = null!;
    private IPageControllerRegistry _controllers = null!;
    private WidgetAncestry _ancestry = null!;

    [SetUp]
    public void SetUp()
    {
        _relations = Substitute.For<IContentRelations>();
        _relations.GetCurrentDraftTargetAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);
        _items = Substitute.For<IContentStore<ContentZoneItemDTO>>();
        _items.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneItemDTO?)null);
        _pages = Substitute.For<IContentStore<PageDTO>>();
        _pages.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PageDTO?)null);
        _widgets = InheritanceTestSupport.Widgets();
        _controllers = InheritanceTestSupport.PageControllers();
        _ancestry = new WidgetAncestry(_relations, _items, _pages, _widgets, _controllers);
    }

    private void InZone(Guid node, Guid zone)
        => _relations.GetCurrentDraftTargetAsync(node, ZoneRelations.Zone, Arg.Any<CancellationToken>()).Returns(zone);

    private void OwnedBy(Guid zone, Guid owner)
        => _relations.GetCurrentDraftTargetAsync(zone, ZoneRelations.Owner, Arg.Any<CancellationToken>()).Returns(owner);

    private void IsItem(Guid node, string component)
        => _items.GetCurrentDraftAsync(node, Arg.Any<CancellationToken>()).Returns(new ContentZoneItemDTO { ComponentName = component });

    private void IsPage(Guid node, string controller)
        => _pages.GetCurrentDraftAsync(node, Arg.Any<CancellationToken>()).Returns(new PageDTO { ControllerName = controller });

    private static (WidgetContextFrameKind, Guid, string, Type?) Shape(WidgetAncestor a)
        => (a.Kind, a.NodeId, a.ComponentName, a.ConfigurationType);

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new WidgetAncestry(null!, _items, _pages, _widgets, _controllers), Throws.ArgumentNullException);
            Assert.That(() => new WidgetAncestry(_relations, null!, _pages, _widgets, _controllers), Throws.ArgumentNullException);
            Assert.That(() => new WidgetAncestry(_relations, _items, null!, _widgets, _controllers), Throws.ArgumentNullException);
            Assert.That(() => new WidgetAncestry(_relations, _items, _pages, null!, _controllers), Throws.ArgumentNullException);
            Assert.That(() => new WidgetAncestry(_relations, _items, _pages, _widgets, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task GetAncestors_NoIds_IsEmpty()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await _ancestry.GetAncestorsAsync(null, null), Is.Empty);
            Assert.That(await _ancestry.GetAncestorsAsync(Guid.Empty, Guid.Empty), Is.Empty);
        });
    }

    [Test]
    public async Task GetAncestors_ItemInPageZone_ReturnsThePage()
    {
        var item = Guid.NewGuid();
        var zone = Guid.NewGuid();
        var page = Guid.NewGuid();
        InZone(item, zone);
        OwnedBy(zone, page);

        var featured = Guid.NewGuid();
        var pageDto = new PageDTO { ControllerName = "Configured" };
        pageDto.Version.SetRelations("config.FeaturedFaqId", [featured], RelationKind.Reference);
        _pages.GetCurrentDraftAsync(page, Arg.Any<CancellationToken>()).Returns(pageDto);

        var ancestors = await _ancestry.GetAncestorsAsync(item, null);

        Assert.Multiple(() =>
        {
            Assert.That(ancestors.Select(Shape), Is.EqualTo(new[]
            {
                (WidgetContextFrameKind.Page, page, "Configured", (Type?)typeof(InheritPageConfig))
            }));
            Assert.That(ancestors[0].Subjects, Is.EqualTo(new[]
            {
                new WidgetContextSubject(page, "pages"),
                new WidgetContextSubject(featured, "faqs", "FeaturedFaqId")
            }));
        });
    }

    [Test]
    public async Task GetAncestors_NestedZone_ReturnsContainersThenPage_NearestFirst()
    {
        var zone = Guid.NewGuid();
        var container = Guid.NewGuid();
        var outerZone = Guid.NewGuid();
        var page = Guid.NewGuid();
        OwnedBy(zone, container);
        InZone(container, outerZone);
        OwnedBy(outerZone, page);
        IsPage(page, "Unknown");

        var faq = Guid.NewGuid();
        var containerDto = new ContentZoneItemDTO { ComponentName = "Faq" };
        containerDto.Version.SetRelations("config.ContainerFaqId", [faq], RelationKind.Reference);
        containerDto.Version.SetRelations("Unrelated", [Guid.NewGuid()], RelationKind.Reference);
        _items.GetCurrentDraftAsync(container, Arg.Any<CancellationToken>()).Returns(containerDto);

        var ancestors = await _ancestry.GetAncestorsAsync(Guid.NewGuid(), zone);

        Assert.Multiple(() =>
        {
            Assert.That(ancestors.Select(Shape), Is.EqualTo(new[]
            {
                (WidgetContextFrameKind.Item, container, "Faq", (Type?)typeof(InheritFaqWidgetConfig)),
                (WidgetContextFrameKind.Page, page, "Unknown", (Type?)null)
            }));
            Assert.That(ancestors[0].Subjects, Is.EqualTo(new[] { new WidgetContextSubject(faq, "faq", "ContainerFaqId") }));
            Assert.That(ancestors[1].Subjects, Is.EqualTo(new[] { new WidgetContextSubject(page, "pages") }));
        });
    }

    [Test]
    public async Task GetAncestors_GlobalZone_OrVanishedOwner_StopsThere()
    {
        var globalZone = Guid.NewGuid();
        var orphanZone = Guid.NewGuid();
        OwnedBy(orphanZone, Guid.NewGuid());

        Assert.Multiple(async () =>
        {
            Assert.That(await _ancestry.GetAncestorsAsync(null, globalZone), Is.Empty);
            Assert.That(await _ancestry.GetAncestorsAsync(null, orphanZone), Is.Empty);
        });
    }

    [Test]
    public async Task GetAncestors_Cycle_StopsAtTheFirstRepeat()
    {
        var zone = Guid.NewGuid();
        var container = Guid.NewGuid();
        OwnedBy(zone, container);
        IsItem(container, "Topic");
        InZone(container, zone);

        var ancestors = await _ancestry.GetAncestorsAsync(null, zone);

        Assert.Multiple(() =>
        {
            Assert.That(ancestors.Select(a => a.NodeId), Is.EqualTo(new[] { container }));
            Assert.That(ancestors[0].Subjects, Is.Empty, "nothing configured");
        });
    }

    [Test]
    public async Task GetAncestorsAsync_InATranslation_ReadsUntranslatedContainersAndPagesAlongTheChain()
    {
        var scope = new ContentVariantScope();
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en", true, 0), new SiteCultureInfo("fr", false, 1), new SiteCultureInfo("fr-ca", false, 2)]);
        var ancestry = new WidgetAncestry(_relations, _items, _pages, _widgets, _controllers, scope, site);
        var (zone, container, outerZone, page) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        OwnedBy(zone, container);
        InZone(container, outerZone);
        OwnedBy(outerZone, page);
        // The container exists only in fr, the page only in the default.
        _items.GetCurrentDraftAsync(container, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current.Culture == "fr" ? new ContentZoneItemDTO { ComponentName = "Topic" } : null);
        _pages.GetCurrentDraftAsync(page, Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default ? new PageDTO { ControllerName = "Configured" } : null);

        IReadOnlyList<WidgetAncestor> ancestors;
        using (scope.Use(new ContentVariant("fr-ca", string.Empty)))
            ancestors = await ancestry.GetAncestorsAsync(null, zone);

        Assert.That(ancestors.Select(a => (a.Kind, a.NodeId)), Is.EqualTo(new[]
        {
            (WidgetContextFrameKind.Item, container),
            (WidgetContextFrameKind.Page, page),
        }));
    }

    [Test]
    public async Task GetAncestorsAsync_InATranslation_NothingInTheChain_StopsTheWalk()
    {
        var scope = new ContentVariantScope();
        var ancestry = new WidgetAncestry(_relations, _items, _pages, _widgets, _controllers, scope);
        var (zone, owner) = (Guid.NewGuid(), Guid.NewGuid());
        OwnedBy(zone, owner);

        IReadOnlyList<WidgetAncestor> ancestors;
        using (scope.Use(new ContentVariant("fr", string.Empty)))
            ancestors = await ancestry.GetAncestorsAsync(null, zone);

        Assert.That(ancestors, Is.Empty);
    }
}
