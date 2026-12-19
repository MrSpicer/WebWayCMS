using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Admin.Slots;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Core.Tests.Editing;

[TestFixture]
public class AdminContentZoneControllerEditingTests
{
    private IEditingAwarenessModel _editing = null!;
    private AdminContentZoneController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _editing = Substitute.For<IEditingAwarenessModel>();
        _editing.Enabled.Returns(true);
        _editing.HeartbeatSeconds.Returns(15);
        _editing.DescribeScreenAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<EditorScreen>(), Arg.Any<CancellationToken>())
            .Returns(c => new EditingScreen(c.ArgAt<string>(0), c.ArgAt<Guid>(1), null, c.ArgAt<EditorScreen>(2), 1));

        var pageStore = Substitute.For<IContentStore<PageDTO>>();
        pageStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PageDTO?)null);
        var layoutStore = Substitute.For<IContentStore<PageLayoutDTO>>();
        layoutStore.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((PageLayoutDTO?)null);
        var model = Substitute.For<IContentZoneReader>();
        model.GetViewModelByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ContentZoneViewModel?)null);
        _controller = new AdminContentZoneController(model, RegistrySubstitutes.Widgets(), pageStore,
            Substitute.For<IPageSetService>(), layoutStore, Substitute.For<ISiteService>(), Substitute.For<ISiteContext>(), [new EditingScreenObserver(_editing)]);
        new MvcHarness().Configure(_controller, ["Admin"]);
    }

    private EditingScreen? Described() =>
        (_controller.ViewData[EditingAwarenessViewModel.ViewDataKey] as EditingAwarenessViewModel)?.Screen;

    [Test]
    public async Task ZoneEdit_DescribesTheZone()
    {
        var id = Guid.NewGuid();
        await _controller.ZoneEdit(id, default);
        Assert.That(Described(), Is.EqualTo(new EditingScreen("contentzones", id, null, EditorScreen.Zone, 1)));
    }

    [Test]
    public async Task PageZones_DescribesThePage()
    {
        var id = Guid.NewGuid();
        await _controller.PageZones(id, default);
        Assert.That(Described(), Is.EqualTo(new EditingScreen("pages", id, null, EditorScreen.PageZones, 1)));
    }

    [Test]
    public async Task LayoutZones_DescribesTheLayout()
    {
        var id = Guid.NewGuid();
        await _controller.LayoutZones(id, default);
        Assert.That(Described(), Is.EqualTo(new EditingScreen("pagelayouts", id, null, EditorScreen.LayoutZones, 1)));
    }
}
