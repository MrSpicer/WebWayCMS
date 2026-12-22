using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Admin.Slots;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Editing;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.Editing;

[TestFixture]
public class AdminContentControllerEditingTests
{
    private MvcHarness _harness = null!;
    private RoleGate _gate = null!;
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private IEditingAwarenessModel _editing = null!;
    private AdminContentController _controller = null!;
    private readonly Guid _id = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _harness = new MvcHarness();
        _gate = new RoleGate(() => _harness.User);
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.UpsertViewPath.Returns("~/Upsert.cshtml");
        _handler.CreateEmptyUpsertViewModel().Returns(_ => new FakeUpsert());
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);
        _handler.ContentType.Returns("ct");
        _handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new FakeUpsert());
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(false, "stale"));
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("ct").Returns(_handler);
        _registry.All.Returns([_handler]);

        _editing = Substitute.For<IEditingAwarenessModel>();
        _editing.Enabled.Returns(true);
        _editing.HeartbeatSeconds.Returns(15);
        _editing.DescribeScreenAsync("ct", Arg.Any<Guid>(), EditorScreen.Form, Arg.Any<CancellationToken>())
            .Returns(c => new EditingScreen("ct", c.ArgAt<Guid>(1), null, EditorScreen.Form, 20));

        _controller = new AdminContentController(_registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(_registry)),
            observers: [new EditingScreenObserver(_editing)], lifecycle: _gate);
        _harness.Configure(_controller, ["Admin"]);
    }

    private static EditingAwarenessViewModel? Stored(ViewResult view) =>
        view.ViewData[EditingAwarenessViewModel.ViewDataKey] as EditingAwarenessViewModel;

    [Test]
    public async Task Edit_DescribesTheFormBeforeLoadingIt()
    {
        var view = (ViewResult)await _controller.Edit("ct", _id, default);

        Assert.That(Stored(view)!.Screen, Is.EqualTo(new EditingScreen("ct", _id, null, EditorScreen.Form, 20)));
        Received.InOrder(() =>
        {
            _editing.DescribeScreenAsync("ct", _id, EditorScreen.Form, Arg.Any<CancellationToken>());
            _handler.GetUpsertViewModelAsync(_id, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task Edit_InTheModal_NoPresence()
    {
        _harness.Configure(_controller, ["Admin"],
            new QueryCollection(new Dictionary<string, StringValues> { ["modal"] = "1" }));

        var view = (ViewResult)await _controller.Edit("ct", _id, default);

        Assert.That(Stored(view), Is.Null);
        await _editing.DidNotReceiveWithAnyArgs().DescribeScreenAsync(default!, default, default, default);
    }

    [Test]
    public async Task EditPost_FailedSaveOfAnItem_KeepsTheCursorItPosted()
    {
        _controller.HttpContext.Request.ContentType = "application/x-www-form-urlencoded";
        _controller.HttpContext.Request.Form = new FormCollection(new Dictionary<string, StringValues>
        {
            [EditingAwarenessViewModel.CursorFieldName] = "4"
        });

        var view = (ViewResult)await _controller.EditPost("ct", _id, default);

        Assert.That(Stored(view)!.Screen.Cursor, Is.EqualTo(4));
    }

    [Test]
    public async Task EditPost_FailedCreateOrInvalidModal_NoPresence()
    {
        var create = (ViewResult)await _controller.EditPost("ct", null, default);
        var empty = (ViewResult)await _controller.EditPost("ct", Guid.Empty, default);
        _harness.Configure(_controller, ["Admin"],
            new QueryCollection(new Dictionary<string, StringValues> { ["modal"] = "1" }));
        var modal = (ViewResult)await _controller.EditPost("ct", _id, default);

        Assert.Multiple(() =>
        {
            Assert.That(Stored(create), Is.Null);
            Assert.That(Stored(empty), Is.Null);
            Assert.That(Stored(modal), Is.Null);
        });
    }
}
