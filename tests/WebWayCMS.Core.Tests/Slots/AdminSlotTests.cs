using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Admin.Slots;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Core.Tests.Slots;

[TestFixture]
public class AdminSlotTests
{
    private static readonly EditingAwarenessViewModel Screen = new(new EditingScreen("pages", Guid.NewGuid(), null, EditorScreen.Form, 3), 15);

    private IEditingAwarenessModel _editing = null!;
    private ViewDataDictionary _viewData = null!;

    [SetUp]
    public void SetUp()
    {
        _editing = Substitute.For<IEditingAwarenessModel>();
        _editing.Enabled.Returns(true);
        _editing.HeartbeatSeconds.Returns(15);
        _viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary());
    }

    private T InContext<T>(T component) where T : ViewComponent
    {
        component.ViewComponentContext = new ViewComponentContext
        {
            ViewContext = new ViewContext { HttpContext = new DefaultHttpContext(), ViewData = _viewData }
        };
        return component;
    }

    private IViewComponentResult Editing(AdminSlot slot) => InContext(new EditingAwarenessSlotViewComponent(_editing)).Invoke(slot, null);

    [Test]
    public void AddAdminSlot_KeepsTheRegistrationOrder_AndRefusesNull()
    {
        var services = new ServiceCollection()
            .AddAdminSlot<PageHistorySlotViewComponent>(AdminSlot.PageEditorActions)
            .AddAdminSlot<EditingAwarenessSlotViewComponent>(AdminSlot.Head);

        Assert.Multiple(() =>
        {
            Assert.That(services.BuildServiceProvider().GetServices<AdminSlotContribution>(), Is.EqualTo(new[]
            {
                new AdminSlotContribution(AdminSlot.PageEditorActions, typeof(PageHistorySlotViewComponent)),
                new AdminSlotContribution(AdminSlot.Head, typeof(EditingAwarenessSlotViewComponent))
            }));
            Assert.That(() => AdminSlotServiceCollectionExtensions.AddAdminSlot<PageHistorySlotViewComponent>(null!, AdminSlot.Head), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void PageHistorySlot_PassesTheEditorToItsView()
    {
        var context = new object();

        var result = (ViewViewComponentResult)InContext(new PageHistorySlotViewComponent()).Invoke(AdminSlot.PageEditorActions, context);

        Assert.That((result.ViewName, result.ViewData!.Model), Is.EqualTo(("PageEditorActions", context)));
    }

    [TestCase(AdminSlot.Head)]
    [TestCase(AdminSlot.Scripts)]
    public void EditingSlot_OnEveryPage_GetsTheHeartbeat(AdminSlot slot)
    {
        var result = (ViewViewComponentResult)Editing(slot);

        Assert.That((result.ViewName, result.ViewData!.Model), Is.EqualTo((slot.ToString(), (object)15)));
    }

    [Test]
    public void EditingSlot_Notice_OnlyOnADescribedScreen()
    {
        Assert.That(((ContentViewComponentResult)Editing(AdminSlot.ScreenNotice)).Content, Is.Empty);

        _viewData[EditingAwarenessViewModel.ViewDataKey] = Screen;

        var result = (ViewViewComponentResult)Editing(AdminSlot.ScreenNotice);
        Assert.That((result.ViewName, result.ViewData!.Model), Is.EqualTo(("ScreenNotice", (object)Screen)));
    }

    [TestCase(AdminSlot.Head)]
    [TestCase(AdminSlot.ScreenNotice)]
    [TestCase(AdminSlot.Scripts)]
    public void EditingSlot_FeatureOff_RendersNothing(AdminSlot slot)
    {
        _editing.Enabled.Returns(false);
        _viewData[EditingAwarenessViewModel.ViewDataKey] = Screen;

        Assert.That(((ContentViewComponentResult)Editing(slot)).Content, Is.Empty);
    }

    [Test]
    public async Task EditingScreenObserver_KeepsTheCursorAFailedSavePosted()
    {
        var node = Guid.NewGuid();
        _editing.DescribeScreenAsync("pages", node, EditorScreen.Form, Arg.Any<CancellationToken>())
            .Returns(new EditingScreen("pages", node, null, EditorScreen.Form, 10));
        var controller = new AdminEditingController(_editing);
        new MvcHarness().Configure(controller, ["Admin"]);
        controller.Request.ContentType = "application/x-www-form-urlencoded";
        controller.Request.Form = new FormCollection(new Dictionary<string, StringValues> { [EditingAwarenessViewModel.CursorFieldName] = "4" });

        await new EditingScreenObserver(_editing).OpeningAsync(new AdminScreen("pages", node, EditorScreen.Form), controller);

        Assert.That(((EditingAwarenessViewModel)controller.ViewData[EditingAwarenessViewModel.ViewDataKey]!).Screen.Cursor, Is.EqualTo(4));
    }

    [Test]
    public void NullArgs_Throw()
    {
        var observer = new EditingScreenObserver(_editing);

        Assert.Multiple(() =>
        {
            Assert.That(() => new EditingScreenObserver(null!), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessSlotViewComponent(null!), Throws.ArgumentNullException);
            Assert.That(() => observer.OpeningAsync(null!, new AdminEditingController(_editing)), Throws.ArgumentNullException);
            Assert.That(() => observer.OpeningAsync(new AdminScreen("pages", Guid.NewGuid(), EditorScreen.Form), null!), Throws.ArgumentNullException);
        });
    }
}
