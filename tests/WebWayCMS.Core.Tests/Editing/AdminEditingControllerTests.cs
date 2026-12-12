using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Core.Tests.Editing;

[TestFixture]
public class AdminEditingControllerTests
{
    private const string UserId = "user-1";

    private IEditingAwarenessModel _model = null!;
    private AdminEditingController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IEditingAwarenessModel>();
        _model.Enabled.Returns(true);
        _controller = new AdminEditingController(_model);
        SignIn(UserId);
    }

    private void SignIn(string? userId)
    {
        var claims = userId is null ? [] : new[] { new Claim(ClaimTypes.NameIdentifier, userId) };
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) },
            RouteData = new RouteData(),
            ActionDescriptor = new ControllerActionDescriptor()
        };
    }

    private static EditingBeatRequest Valid() => new()
    {
        SessionId = Guid.NewGuid(),
        ContentType = "pages",
        NodeId = Guid.NewGuid(),
        Screen = EditorScreen.PageZones
    };

    [Test]
    public async Task EveryAction_NoModel_NotFound()
    {
        var controller = new AdminEditingController();
        Assert.Multiple(async () =>
        {
            Assert.That(await controller.Heartbeat(Valid(), default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.Leave(Guid.NewGuid(), default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.Active(new EditingActiveRequest(), default), Is.InstanceOf<NotFoundResult>());
        });
    }

    [Test]
    public async Task EveryAction_Disabled_NotFound()
    {
        _model.Enabled.Returns(false);
        Assert.Multiple(async () =>
        {
            Assert.That(await _controller.Heartbeat(Valid(), default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Leave(Guid.NewGuid(), default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await _controller.Active(new EditingActiveRequest(), default), Is.InstanceOf<NotFoundResult>());
        });
    }

    [Test]
    public async Task EveryAction_NoUserId_Forbidden()
    {
        SignIn(null);
        Assert.Multiple(async () =>
        {
            Assert.That(await _controller.Heartbeat(Valid(), default), Is.InstanceOf<ForbidResult>());
            Assert.That(await _controller.Leave(Guid.NewGuid(), default), Is.InstanceOf<ForbidResult>());
            Assert.That(await _controller.Active(new EditingActiveRequest(), default), Is.InstanceOf<ForbidResult>());
        });
    }

    [Test]
    public async Task Heartbeat_MissingOrIncomplete_BadRequest()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await _controller.Heartbeat(null, default), Is.InstanceOf<BadRequestObjectResult>());
            Assert.That(await _controller.Heartbeat(Valid() with { SessionId = Guid.Empty }, default), Is.InstanceOf<BadRequestObjectResult>());
        });
        await _model.DidNotReceiveWithAnyArgs().BeatAsync(default!, default!, default);
    }

    [Test]
    public async Task Heartbeat_SessionOfAnotherUser_Conflict()
    {
        _model.BeatAsync(UserId, Arg.Any<EditingBeatRequest>(), Arg.Any<CancellationToken>()).Returns((EditingStatus?)null);
        Assert.That(await _controller.Heartbeat(Valid(), default), Is.InstanceOf<ConflictObjectResult>());
    }

    [Test]
    public async Task Heartbeat_Answers_TheStatus()
    {
        var request = Valid();
        var status = new EditingStatus([], [], 3, DateTime.UtcNow);
        _model.BeatAsync(UserId, request, Arg.Any<CancellationToken>()).Returns(status);

        var result = await _controller.Heartbeat(request, default);

        Assert.That(((JsonResult)result).Value, Is.SameAs(status));
    }

    [Test]
    public async Task Leave_EmptySession_BadRequest_ElseForgetsIt()
    {
        var session = Guid.NewGuid();
        Assert.That(await _controller.Leave(Guid.Empty, default), Is.InstanceOf<BadRequestResult>());
        Assert.That(await _controller.Leave(session, default), Is.InstanceOf<NoContentResult>());
        await _model.Received(1).LeaveAsync(UserId, session, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Active_MissingBody_BadRequest_ElseTheMap()
    {
        var node = Guid.NewGuid();
        var map = new Dictionary<Guid, IReadOnlyList<EditingPresenceEntry>>
        {
            [node] = [new EditingPresenceEntry("Jane", "Form", false, DateTime.UtcNow)]
        };
        _model.ListActiveForNodesAsync(UserId, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == node), Arg.Any<CancellationToken>())
            .Returns(map);

        Assert.That(await _controller.Active(null, default), Is.InstanceOf<BadRequestObjectResult>());
        var result = await _controller.Active(new EditingActiveRequest { NodeIds = [node] }, default);

        Assert.That(((JsonResult)result).Value, Is.SameAs(map));
    }
}
