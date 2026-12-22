using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Pages;
using WebWayCMS.Services.Permissions;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

/// <summary>The zone editor offers only the widgets the user may add to the zone.</summary>
[TestFixture]
public class ContentZonePalettePermissionTests
{
    private static readonly Guid LayoutNodeId = Guid.NewGuid();
    private IContentZoneReader _model = null!;
    private IWidgetRegistry _registry = null!;
    private IContentFieldAccess _access = null!;
    private ContentZoneViewComponent _component = null!;

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IContentZoneReader>();
        _registry = RegistrySubstitutes.Widgets();
        _registry.GetComponentsByCategory().Returns(new Dictionary<string, IReadOnlyList<WidgetRegistrationInfo>>
        {
            ["Content"] = [new() { Name = "Hero" }, new() { Name = "Banner" }],
            ["Forms"] = [new() { Name = "Contact" }],
        });
        _access = Substitute.For<IContentFieldAccess>();
        _access.UsableComponentsAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "hero" });
        var layouts = Substitute.For<IPageLayoutResolver>();
        layouts.ResolveForFileAsync(Arg.Any<Microsoft.AspNetCore.Http.HttpContext>(), "_Layout", Arg.Any<CancellationToken>())
            .Returns(new ResolvedPageLayout(LayoutNodeId, "_Layout"));
        _component = new ContentZoneViewComponent(_model, _registry);
        ViewComponentHarness.Attach(_component, s => s
            .AddSingleton(layouts)
            .AddSingleton(_access)
            .AddSingleton(Substitute.For<Microsoft.AspNetCore.Mvc.ViewEngines.ICompositeViewEngine>()));
        _component.ViewComponentContext.ViewContext.ExecutingFilePath = "/Views/Shared/_Layout.cshtml";
        _component.ViewComponentContext.ViewData["ContentZone:RenderMode"] = WidgetRenderMode.Edit;
    }

    private IReadOnlyDictionary<string, IReadOnlyList<WidgetRegistrationInfo>> Palette()
        => (IReadOnlyDictionary<string, IReadOnlyList<WidgetRegistrationInfo>>)_component.ViewComponentContext.ViewData["ComponentsByCategory"]!;

    [Test]
    public async Task Edit_OffersTheWidgetsTheUserMayAdd_UnderTheZone()
    {
        var zone = Guid.NewGuid();
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "X", Arg.Any<CancellationToken>())
            .Returns(new ContentZoneViewModel { Id = zone, Name = "X", ZoneObjects = [] });

        await _component.InvokeAsync(zoneName: "X", layout: true);

        Assert.Multiple(() =>
        {
            Assert.That(Palette().Keys, Is.EqualTo(new[] { "Content" }));
            Assert.That(Palette()["Content"].Select(w => w.Name), Is.EqualTo(new[] { "Hero" }));
        });
        await _access.Received(1).UsableComponentsAsync("contentzoneitems", zone,
            Arg.Is<IReadOnlyCollection<string>>(k => k.SequenceEqual(new[] { "Hero", "Banner", "Contact" })), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Edit_AZoneWithoutAnId_AsksWithoutAParent()
    {
        _model.GetOrCreateViewModelByPageSlotAsync(LayoutNodeId, "X", Arg.Any<CancellationToken>())
            .Returns(new ContentZoneViewModel { Id = Guid.Empty, Name = "X", ZoneObjects = [] });

        await _component.InvokeAsync(zoneName: "X", layout: true);

        await _access.Received(1).UsableComponentsAsync("contentzoneitems", null, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
    }
}
