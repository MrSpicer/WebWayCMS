using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Pages;
using WebWayCMS.Services.WidgetInheritance;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class ContentZoneViewComponentContextTests
{
    private IContentZoneModel _model = null!;
    private IWidgetInheritanceResolver _resolver = null!;
    private IPageControllerRegistry _pages = null!;
    private ContentZoneViewComponent _component = null!;
    private Microsoft.AspNetCore.Http.DefaultHttpContext _http = null!;
    private List<WidgetContext> _resolvedAgainst = null!;

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IContentZoneModel>();
        _resolver = Substitute.For<IWidgetInheritanceResolver>();
        _resolvedAgainst = [];
        _resolver.ResolveAsync(Arg.Do<WidgetContext>(_resolvedAgainst.Add), Arg.Any<WidgetConfiguration>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        var info = new PageControllerInfo { Name = "Configured", ConfigurationType = typeof(InheritPageConfig) };
        _pages = Substitute.For<IPageControllerRegistry>();
        _pages.GetByName("Configured").Returns(info);
        _component = new ContentZoneViewComponent(_model, Substitute.For<IWidgetRegistry>());
        _http = ViewComponentHarness.Attach(_component, services =>
        {
            services.AddSingleton(_resolver);
            services.AddSingleton(_pages);
            services.AddSingleton(Substitute.For<ICompositeViewEngine>());
        });
    }

    private WidgetContext Stored => (WidgetContext)_component.ViewData[WidgetContext.ViewDataKey]!;

    private static ContentZoneObject Obj(object config, int ordinal = 0)
        => new() { Id = Guid.NewGuid(), ComponentName = "W", Ordinal = ordinal, ComponentProperties = config };

    private ContentZoneViewModel Zone(params ContentZoneObject[] items)
    {
        var vm = new ContentZoneViewModel { Id = Guid.NewGuid(), Name = "Main", ZoneObjects = items.ToList() };
        _model.GetOrCreateViewModelByPageSlotAsync(Arg.Any<Guid>(), "Main", Arg.Any<CancellationToken>()).Returns(vm);
        _model.GetOrCreateViewModelByItemSlotAsync(Arg.Any<Guid>(), "Main", Arg.Any<CancellationToken>()).Returns(vm);
        return vm;
    }

    private PageDTO Page(string controller, params Guid[] featured)
    {
        var page = new PageDTO { ControllerName = controller, Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } };
        page.Version.SetRelations("config.FeaturedFaqId", featured, RelationKind.Reference);
        _http.Items["CMS:PageData"] = page;
        return page;
    }

    private static InheritWidgetConfig Bound()
        => new() { InheritBindings = new Dictionary<string, InheritBinding> { ["FaqId"] = new("faqs", null) } };

    [Test]
    public async Task TopLevelZone_StartsWithThePageFrame_ThenItsZoneFrame()
    {
        var featured = Guid.NewGuid();
        var page = Page("Configured", featured);
        var plain = Obj(new InheritWidgetConfig(), ordinal: 2);
        var bound = Obj(Bound(), ordinal: 1);
        var vm = Zone(plain, bound);

        await _component.InvokeAsync(zoneName: "Main");

        var pageFrame = Stored.Frames[0];
        var zoneFrame = Stored.Frames[1];
        Assert.Multiple(() =>
        {
            Assert.That(Stored.Frames, Has.Count.EqualTo(2));
            Assert.That(pageFrame.Kind, Is.EqualTo(WidgetContextFrameKind.Page));
            Assert.That(pageFrame.ComponentName, Is.EqualTo("Configured"));
            Assert.That(pageFrame.Subjects, Is.EqualTo(new[]
            {
                new WidgetContextSubject(page.Version.Node.Id, "pages"),
                new WidgetContextSubject(featured, "faqs", "FeaturedFaqId")
            }));
            Assert.That(zoneFrame.Kind, Is.EqualTo(WidgetContextFrameKind.Zone));
            Assert.That(zoneFrame.NodeId, Is.EqualTo(vm.Id));
            Assert.That(zoneFrame.Slot, Is.EqualTo("Main"));
            Assert.That(zoneFrame.ZoneItems.Select(i => i.NodeId), Is.EqualTo(new[] { bound.Id, plain.Id }));
            Assert.That(zoneFrame.ZoneItems[0].Configuration, Is.SameAs(bound.ComponentProperties));
            Assert.That(_resolvedAgainst.Single().Frames, Is.EqualTo(new[] { pageFrame }), "resolved before the zone frame is added");
        });
        await _resolver.Received(1).ResolveAsync(Arg.Any<WidgetContext>(), (WidgetConfiguration)bound.ComponentProperties, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task NestedZone_ExtendsTheInheritedContext_WithoutAnotherPageFrame()
    {
        Page("Configured");
        var inherited = WidgetContext.Empty
            .Push(new WidgetContextFrame { Kind = WidgetContextFrameKind.Page, NodeId = Guid.NewGuid() })
            .Push(new WidgetContextFrame { Kind = WidgetContextFrameKind.Item, NodeId = Guid.NewGuid() });
        _component.ViewData[WidgetContext.ViewDataKey] = inherited;
        _component.ViewData["ContentZone:ParentItemId"] = Guid.NewGuid();
        Zone(Obj(Bound()));

        await _component.InvokeAsync(zoneName: "Main");

        Assert.Multiple(() =>
        {
            Assert.That(Stored.Frames, Has.Count.EqualTo(3));
            Assert.That(Stored.Frames[^1].Kind, Is.EqualTo(WidgetContextFrameKind.Zone));
            Assert.That(_resolvedAgainst.Single(), Is.SameAs(inherited));
        });
    }

    [Test]
    public async Task EditMode_ExtendsTheContextToo()
    {
        Page("Unknown");
        Zone(Obj(Bound()));

        await _component.InvokeAsync(zoneName: "Main", editMode: true);

        Assert.Multiple(() =>
        {
            Assert.That(Stored.Frames[0].Subjects, Has.Count.EqualTo(1), "no configuration type: the page alone");
            Assert.That(_resolvedAgainst, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task NoPage_NoResolver_NonWidgetItems_StillAddsTheZoneFrame()
    {
        var component = new ContentZoneViewComponent(_model, Substitute.For<IWidgetRegistry>());
        ViewComponentHarness.Attach(component);
        var zoneId = Guid.NewGuid();
        _model.GetViewModelByIdAsync(zoneId, Arg.Any<CancellationToken>())
            .Returns(new ContentZoneViewModel { Id = zoneId, Name = "Footer", ZoneObjects = [Obj(new { })] });

        await component.InvokeAsync(zoneName: "Footer", zoneId: zoneId);

        var context = (WidgetContext)component.ViewData[WidgetContext.ViewDataKey]!;
        Assert.That(context.Frames.Single().Kind, Is.EqualTo(WidgetContextFrameKind.Zone));
    }

    [Test]
    public async Task PageWithoutRequestServices_FrameHoldsJustThePage()
    {
        var component = new ContentZoneViewComponent(_model, Substitute.For<IWidgetRegistry>());
        var http = ViewComponentHarness.Attach(component);
        var withoutRegistry = new ContentZoneViewComponent(_model, Substitute.For<IWidgetRegistry>());
        var otherHttp = ViewComponentHarness.Attach(withoutRegistry, s => s.AddSingleton(Substitute.For<ICompositeViewEngine>()));
        var page = new PageDTO { ControllerName = "Configured", Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } };
        http.Items["CMS:PageData"] = page;
        otherHttp.Items["CMS:PageData"] = page;
        Zone(Obj(Bound()));

        await component.InvokeAsync(zoneName: "Main");
        await withoutRegistry.InvokeAsync(zoneName: "Main");

        var expected = new[] { new WidgetContextSubject(page.Version.Node.Id, "pages") };
        Assert.Multiple(() =>
        {
            Assert.That(((WidgetContext)component.ViewData[WidgetContext.ViewDataKey]!).Frames[0].Subjects, Is.EqualTo(expected));
            Assert.That(((WidgetContext)withoutRegistry.ViewData[WidgetContext.ViewDataKey]!).Frames[0].Subjects, Is.EqualTo(expected));
        });
    }
}
