using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Pages;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class ContentZoneViewComponentTests
{
    private IContentZoneReader _model = null!;
    private IWidgetRegistry _registry = null!;
    private ContentZoneViewComponent _component = null!;
    private Microsoft.AspNetCore.Http.DefaultHttpContext _http = null!;
    private IPageLayoutResolver _layouts = null!;

    private static readonly Guid LayoutNodeId = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IContentZoneReader>();
        _registry = RegistrySubstitutes.Widgets();
        _layouts = Substitute.For<IPageLayoutResolver>();
        _layouts.ResolveForFileAsync(Arg.Any<Microsoft.AspNetCore.Http.HttpContext>(), "_Layout", Arg.Any<CancellationToken>())
            .Returns(new ResolvedPageLayout(LayoutNodeId, "_Layout"));
        _component = new ContentZoneViewComponent(_model, _registry);
        _http = ViewComponentHarness.Attach(_component, s => s
            .AddSingleton(_layouts)
            .AddSingleton(Substitute.For<Microsoft.AspNetCore.Mvc.ViewEngines.ICompositeViewEngine>()));
        // Layout zones live in a layout file; the zone resolves the page layout naming the executing file.
        _component.ViewComponentContext.ViewContext.ExecutingFilePath = "/Views/Shared/_Layout.cshtml";
    }

    private static ContentZoneViewModel ZoneVm(bool withItems = false, Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Name = "Z",
        ZoneObjects = withItems ? new List<ContentZoneObject> { new() } : new List<ContentZoneObject>()
    };

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ContentZoneViewComponent(null!, _registry), Throws.ArgumentNullException);
            Assert.That(() => new ContentZoneViewComponent(_model, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task ZoneId_DirectLookup_RendersZone()
    {
        var zoneId = Guid.NewGuid();
        _model.GetViewModelByIdAsync(zoneId, Arg.Any<CancellationToken>()).Returns(ZoneVm(withItems: true));

        var result = await _component.InvokeAsync(zoneId: zoneId);

        Assert.That(result, Is.InstanceOf<ViewViewComponentResult>());
    }

    [Test]
    public async Task WhitespaceZoneName_RendersEmpty()
    {
        Assert.That(await _component.InvokeAsync(zoneName: "  "), Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public async Task PageScoped_TopLevelSlot_GetsOrCreatesByPageSlot()
    {
        var pageNodeId = Guid.NewGuid();
        _http.Items["CMS:PageData"] = new PageDTO
        {
            Version = new ContentVersion { Node = new ContentNode { Id = pageNodeId } }
        };
        _model.GetOrCreateViewModelByPageSlotAsync(pageNodeId, "Main", Arg.Any<CancellationToken>()).Returns(ZoneVm(withItems: true));

        var result = await _component.InvokeAsync(zoneName: "Main");

        Assert.That(result, Is.InstanceOf<ViewViewComponentResult>());
    }

    [Test]
    public async Task PageScoped_NestedSlot_GetsOrCreatesByItemSlot()
    {
        var pageNodeId = Guid.NewGuid();
        _http.Items["CMS:PageData"] = new PageDTO
        {
            Version = new ContentVersion { Node = new ContentNode { Id = pageNodeId } }
        };
        _component.ViewComponentContext.ViewData["ContentZone:ParentItemId"] = Guid.NewGuid();
        _model.GetOrCreateViewModelByItemSlotAsync(Arg.Any<Guid>(), "Sub", Arg.Any<CancellationToken>()).Returns(ZoneVm(withItems: true));

        var result = await _component.InvokeAsync(zoneName: "Sub");

        Assert.That(result, Is.InstanceOf<ViewViewComponentResult>());
    }

    [Test]
    public async Task NestedSlot_WithoutPageData_GetsOrCreatesByItemSlot()
    {
        _component.ViewComponentContext.ViewData["ContentZone:ParentItemId"] = Guid.NewGuid();
        _model.GetOrCreateViewModelByItemSlotAsync(Arg.Any<Guid>(), "Sub", Arg.Any<CancellationToken>()).Returns(ZoneVm(withItems: true));

        var result = await _component.InvokeAsync(zoneName: "Sub");

        Assert.That(result, Is.InstanceOf<ViewViewComponentResult>());
    }

    [Test]
    public async Task InheritedEditMode_FromViewData_RendersEditView()
    {
        _component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "X", Arg.Any<CancellationToken>()).Returns(ZoneVm());
        _registry.GetComponentsByCategory().Returns(new Dictionary<string, IReadOnlyList<WidgetRegistrationInfo>>());

        var result = await _component.InvokeAsync(zoneName: "X", layout: true);

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("Edit"));
            Assert.That(_component.ViewComponentContext.ViewData["ContentZone:RenderMode"], Is.EqualTo(WidgetRenderMode.Edit));
            Assert.That(_component.ViewComponentContext.ViewData.ContainsKey("ComponentsByCategory"), Is.True);
        });
    }

    [Test]
    public async Task LayoutZone_GetsOrCreatesTheLayoutsSlot()
    {
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "Footer", Arg.Any<CancellationToken>()).Returns(ZoneVm(withItems: true));

        var result = await _component.InvokeAsync(zoneName: "Footer", layout: true);

        Assert.That(result, Is.InstanceOf<ViewViewComponentResult>());
        await _layouts.Received(1).ResolveForFileAsync(_http, "_Layout", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task LayoutZone_NoPageLayoutNamesTheFile_RendersNothing()
    {
        _component.ViewComponentContext.ViewContext.ExecutingFilePath = "/Views/Shared/_LayoutOther.cshtml";

        var result = await _component.InvokeAsync(zoneName: "Footer", layout: true);

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
        await _model.DidNotReceive().GetOrCreateViewModelByPageSlotAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task LayoutZone_NoExecutingFile_RendersNothing()
    {
        _component.ViewComponentContext.ViewContext.ExecutingFilePath = null;

        var result = await _component.InvokeAsync(zoneName: "Footer", layout: true);

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
        await _layouts.DidNotReceive().ResolveForFileAsync(Arg.Any<Microsoft.AspNetCore.Http.HttpContext>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task LayoutZone_NoResolverRegistered_RendersNothing()
    {
        var component = new ContentZoneViewComponent(_model, _registry);
        ViewComponentHarness.Attach(component);
        component.ViewComponentContext.ViewContext.ExecutingFilePath = "/Views/Shared/_Layout.cshtml";

        var result = await component.InvokeAsync(zoneName: "Footer", layout: true);

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public async Task NullViewModel_BuildsEmptyAndRendersEmptyContent()
    {
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "X", Arg.Any<CancellationToken>()).Returns((ContentZoneViewModel)null!);

        var result = await _component.InvokeAsync(zoneName: "X", layout: true);

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public async Task EditMode_RendersEditViewAndSetsComponents()
    {
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "X", Arg.Any<CancellationToken>()).Returns(ZoneVm());
        _registry.GetComponentsByCategory().Returns(new Dictionary<string, IReadOnlyList<WidgetRegistrationInfo>>());

        var result = await _component.InvokeAsync(zoneName: "X", layout: true, editMode: true);

        Assert.Multiple(() =>
        {
            Assert.That(ViewComponentHarness.ViewName(result), Is.EqualTo("Edit"));
            Assert.That(_component.ViewComponentContext.ViewData["ContentZone:RenderMode"], Is.EqualTo(WidgetRenderMode.Edit));
            Assert.That(_component.ViewComponentContext.ViewData.ContainsKey("ComponentsByCategory"), Is.True);
        });
    }

    // ─── edit mode: owning page (drag-and-drop scope) ─────────────────────────

    private ContentZoneViewModel EditVm(object result)
        => (ContentZoneViewModel)((ViewViewComponentResult)result).ViewData!.Model!;

    [Test]
    public async Task EditMode_ZoneIdLookup_ResolvesOwnerPage()
    {
        var zoneId = Guid.NewGuid();
        var pageId = Guid.NewGuid();
        _model.GetViewModelByIdAsync(zoneId, Arg.Any<CancellationToken>()).Returns(ZoneVm(id: zoneId));
        _model.GetParentPageNodeForZoneAsync(zoneId, Arg.Any<CancellationToken>()).Returns(pageId);

        var result = await _component.InvokeAsync(zoneName: "Main", zoneId: zoneId, editMode: true);

        Assert.Multiple(() =>
        {
            Assert.That(EditVm(result).OwnerPageNodeId, Is.EqualTo(pageId));
            Assert.That(_component.ViewComponentContext.ViewData["ContentZone:OwnerPageId"], Is.EqualTo(pageId));
        });
    }

    [Test]
    public async Task EditMode_ZoneIdLookupMissingZone_HasNoOwner()
    {
        _model.GetViewModelByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneViewModel?)null);

        var result = await _component.InvokeAsync(zoneName: "Main", zoneId: Guid.NewGuid(), editMode: true);

        Assert.That(EditVm(result).OwnerPageNodeId, Is.Null);
        await _model.DidNotReceive().GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task EditMode_PageSlot_OwnerIsThePage()
    {
        var pageNodeId = Guid.NewGuid();
        _http.Items["CMS:PageData"] = new PageDTO { Version = new ContentVersion { Node = new ContentNode { Id = pageNodeId } } };
        _model.GetOrCreateViewModelByPageSlotAsync(pageNodeId, "Main", Arg.Any<CancellationToken>()).Returns(ZoneVm());

        var result = await _component.InvokeAsync(zoneName: "Main", editMode: true);

        Assert.That(EditVm(result).OwnerPageNodeId, Is.EqualTo(pageNodeId));
        await _model.DidNotReceive().GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task EditMode_NestedZone_InheritsOwnerOrResolvesIt()
    {
        var inherited = Guid.NewGuid();
        var resolved = Guid.NewGuid();
        var vm = ZoneVm();
        _model.GetOrCreateViewModelByItemSlotAsync(Arg.Any<Guid>(), "Left", Arg.Any<CancellationToken>()).Returns(vm);
        _model.GetParentPageNodeForZoneAsync(vm.Id, Arg.Any<CancellationToken>()).Returns(resolved);

        _component.ViewComponentContext.ViewData["ContentZone:ParentItemId"] = Guid.NewGuid();
        _component.ViewComponentContext.ViewData["ContentZone:OwnerPageId"] = inherited;
        var inheritedResult = EditVm(await _component.InvokeAsync(zoneName: "Left", editMode: true)).OwnerPageNodeId;

        // A null owner (the enclosing zone is global) is a resolved answer: inherited, not looked up.
        _component.ViewComponentContext.ViewData["ContentZone:OwnerPageId"] = null;
        var inheritedNullResult = EditVm(await _component.InvokeAsync(zoneName: "Left", editMode: true)).OwnerPageNodeId;
        await _model.DidNotReceive().GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());

        _component.ViewComponentContext.ViewData.Remove("ContentZone:OwnerPageId");
        var resolvedResult = EditVm(await _component.InvokeAsync(zoneName: "Left", editMode: true)).OwnerPageNodeId;

        Assert.Multiple(() =>
        {
            Assert.That(inheritedResult, Is.EqualTo(inherited));
            Assert.That(inheritedNullResult, Is.Null);
            Assert.That(resolvedResult, Is.EqualTo(resolved));
        });
    }

    [Test]
    public async Task NestedSlot_WithoutOwningItem_RendersNothingInsteadOfAliasingThePageSlot()
    {
        // A zone view (e.g. a host override) that never set ContentZone:ParentItemId: resolving the
        // page slot by name would hand back the enclosing zone and recurse.
        var pageNodeId = Guid.NewGuid();
        _http.Items["CMS:PageData"] = new PageDTO { Version = new ContentVersion { Node = new ContentNode { Id = pageNodeId } } };
        _component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.View;

        var result = await _component.InvokeAsync(zoneName: "Main");

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
        await _model.DidNotReceive().GetOrCreateViewModelByPageSlotAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task EditMode_LayoutZone_OwnerIsTheLayoutWithoutLookup()
    {
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "Header", Arg.Any<CancellationToken>()).Returns(ZoneVm());

        var result = await _component.InvokeAsync(zoneName: "Header", layout: true, editMode: true);

        Assert.That(EditVm(result).OwnerPageNodeId, Is.EqualTo(LayoutNodeId));
        await _model.DidNotReceive().GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task TopLevelZone_NoPageLayoutOrOwningItem_RendersNothing()
    {
        // There are no name-based zones: a top-level zone outside a page view, not marked as a layout zone, has no owner.
        var result = await _component.InvokeAsync(zoneName: "Header", editMode: true);

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public async Task NoItems_NotEditMode_RendersEmpty()
    {
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "X", Arg.Any<CancellationToken>()).Returns(ZoneVm(withItems: false));

        var result = await _component.InvokeAsync(zoneName: "X", layout: true);

        Assert.That(result, Is.InstanceOf<ContentViewComponentResult>());
    }

    [Test]
    public async Task PublicMode_SetsViewRenderModeInViewData()
    {
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "X", Arg.Any<CancellationToken>()).Returns(ZoneVm(withItems: true));

        await _component.InvokeAsync(zoneName: "X", layout: true);

        Assert.That(_component.ViewComponentContext.ViewData["ContentZone:RenderMode"], Is.EqualTo(WidgetRenderMode.View));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task WidgetThatIsNotInstalled_IsLeftOutOfThePage_AndMarkedInTheEditor(bool editMode)
    {
        var selector = Substitute.For<Microsoft.AspNetCore.Mvc.ViewComponents.IViewComponentSelector>();
        selector.SelectComponent("Known").Returns(new Microsoft.AspNetCore.Mvc.ViewComponents.ViewComponentDescriptor());
        selector.SelectComponent("Gone").Returns((Microsoft.AspNetCore.Mvc.ViewComponents.ViewComponentDescriptor?)null);
        ViewComponentHarness.Attach(_component, s => s
            .AddSingleton(selector)
            .AddSingleton(Substitute.For<Microsoft.AspNetCore.Mvc.ViewEngines.ICompositeViewEngine>()));
        _registry.GetComponentsByCategory().Returns(new Dictionary<string, IReadOnlyList<WidgetRegistrationInfo>>());
        var vm = ZoneVm();
        vm.ZoneObjects = [new() { ComponentName = "Known" }, new() { ComponentName = "Gone" }];
        _model.GetViewModelByIdAsync(vm.Id, Arg.Any<CancellationToken>()).Returns(vm);

        await _component.InvokeAsync(zoneId: vm.Id, editMode: editMode);

        Assert.That(vm.ZoneObjects.Select(o => (o.ComponentName, o.IsInstalled)), Is.EqualTo(editMode
            ? new[] { ("Known", true), ("Gone", false) }
            : new[] { ("Known", true) }));
    }
}
