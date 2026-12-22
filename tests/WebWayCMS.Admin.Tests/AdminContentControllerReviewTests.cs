using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

/// <summary>The review actions: Submit / Approve / Reject, Save and Submit, and a publish that waits on approval.</summary>
[TestFixture]
public class AdminContentControllerReviewTests
{
    private sealed class Upsert
    {
        public string? Title { get; set; }
    }

    private MvcHarness _harness = null!;
    private IContentLifecycle _lifecycle = null!;
    private IAdminCrudHandler _handler = null!;
    private AdminContentController _controller = null!;
    private readonly Guid _nodeId = Guid.NewGuid();
    private readonly HashSet<ContentLifecycleAction> _denied = [];
    private string _denyReason = "Not allowed.";

    [SetUp]
    public void SetUp()
    {
        _denied.Clear();
        _denyReason = "Not allowed.";
        _harness = new MvcHarness();
        _lifecycle = Substitute.For<IContentLifecycle>();
        _lifecycle.AuthorizeAsync(Arg.Any<ContentOperation>(), Arg.Any<CancellationToken>())
            .Returns(call => _denied.Contains(call.Arg<ContentOperation>().Action)
                ? ContentGuardDecision.Deny(_denyReason)
                : ContentGuardDecision.Allow);
        var registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("ct");
        _handler.UpsertViewPath.Returns("~/Upsert.cshtml");
        _handler.CreateEmptyUpsertViewModel().Returns(_ => new Upsert());
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);
        _handler.SupportsPublishing.Returns(true);
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true, NodeId: _nodeId));
        _handler.ReviewAsync(_nodeId, Arg.Any<ContentLifecycleAction>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));
        registry.GetHandler("ct").Returns(_handler);
        registry.All.Returns([_handler]);

        _controller = new AdminContentController(registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(registry)), lifecycle: _lifecycle);
        _harness.Configure(_controller, ["Editor"]);
    }

    [TestCase("submit", ContentLifecycleAction.Submit, AdminContentController.SubmittedMessage)]
    [TestCase("Approve", ContentLifecycleAction.Approve, AdminContentController.ApprovedMessage)]
    [TestCase("reject", ContentLifecycleAction.Reject, AdminContentController.RejectedMessage)]
    public async Task Review_RunsTheAction_WithTheReason_AndFlashesIt(string posted, ContentLifecycleAction action, string message)
    {
        var result = await _controller.Review("ct", _nodeId, posted, "why", null, default);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
            Assert.That(_controller.TempData["Success"], Is.EqualTo(message));
        });
        await _handler.Received(1).ReviewAsync(_nodeId, action, "why", Arg.Any<CancellationToken>());
    }

    [TestCase(null)]
    [TestCase("publish")]
    public async Task Review_NotAReviewAction_IsABadRequest(string? posted)
    {
        var result = await _controller.Review("ct", _nodeId, posted, null, null, default);

        Assert.That(result, Is.InstanceOf<BadRequestResult>());
        await _handler.DidNotReceiveWithAnyArgs().ReviewAsync(default, default);
    }

    [Test]
    public async Task Review_Denied_IsForbidden()
    {
        _denied.Add(ContentLifecycleAction.Approve);

        var result = await _controller.Review("ct", _nodeId, "approve", null, null, default);

        Assert.That(result, Is.InstanceOf<ForbidResult>());
        await _handler.DidNotReceiveWithAnyArgs().ReviewAsync(default, default);
    }

    [Test]
    public async Task Review_AFailure_FlashesItsMessage()
    {
        _handler.ReviewAsync(_nodeId, ContentLifecycleAction.Reject, null, Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "Only a draft in review or an approved draft can be rejected."));

        await _controller.Review("ct", _nodeId, "reject", null, null, default);

        Assert.That(_controller.TempData["Error"], Is.EqualTo("Only a draft in review or an approved draft can be rejected."));
    }

    [Test]
    public async Task Review_ATypeWithoutPublishing_IsRefused()
    {
        _handler.SupportsPublishing.Returns(false);

        var result = await _controller.Review("ct", _nodeId, "submit", null, null, default);

        Assert.That(result, Is.Not.InstanceOf<RedirectToActionResult>());
        await _handler.DidNotReceiveWithAnyArgs().ReviewAsync(default, default);
    }

    [Test]
    public async Task EditPost_SaveAndSubmit_SavesThenSubmits()
    {
        await _controller.EditPost("ct", _nodeId, default, submitAction: "submit");

        Assert.That(_controller.TempData["Success"], Is.EqualTo(AdminContentController.SubmittedMessage));
        Received.InOrder(() =>
        {
            _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
            _handler.ReviewAsync(_nodeId, ContentLifecycleAction.Submit, null, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task EditPost_SaveAndSubmit_WithoutSubmit_KeepsTheDraftAndFlashes()
    {
        _denied.Add(ContentLifecycleAction.Submit);

        await _controller.EditPost("ct", _nodeId, default, submitAction: "submit");

        Assert.That(_controller.TempData["Error"], Is.EqualTo(AdminContentController.SubmitDeniedMessage));
        await _handler.DidNotReceiveWithAnyArgs().ReviewAsync(default, default);
    }

    [Test]
    public async Task EditPost_SaveAndSubmit_ARefusedSubmit_FlashesItsMessage()
    {
        _handler.ReviewAsync(_nodeId, ContentLifecycleAction.Submit, null, Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "Only a draft can be submitted for approval."));

        await _controller.EditPost("ct", _nodeId, default, submitAction: "submit");

        Assert.That(_controller.TempData["Error"], Is.EqualTo("Only a draft can be submitted for approval."));
    }

    [Test]
    public async Task EditPost_SaveAndSubmit_OfATypeWithoutPublishing_OnlySaves()
    {
        _handler.SupportsPublishing.Returns(false);

        await _controller.EditPost("ct", _nodeId, default, submitAction: "submit");

        await _handler.DidNotReceiveWithAnyArgs().ReviewAsync(default, default);
    }

    [Test]
    public async Task EditPost_SaveAndPublish_OfADraftAwaitingApproval_SaysItMustBeApproved()
    {
        _denied.Add(ContentLifecycleAction.Publish);
        _denyReason = PermissionLifecycleGuard.ApprovalRequiredMessage;

        await _controller.EditPost("ct", _nodeId, default, submitAction: "publish");

        Assert.That(_controller.TempData["Error"], Is.EqualTo(AdminContentController.ApprovalPendingMessage));
        await _handler.DidNotReceiveWithAnyArgs().PublishAsync(default);
    }

    [Test]
    public async Task Publish_ADraftAwaitingApproval_FlashesWhy_InsteadOfForbidding()
    {
        _denied.Add(ContentLifecycleAction.Publish);
        _denyReason = PermissionLifecycleGuard.ApprovalRequiredMessage;

        var result = await _controller.Publish("ct", _nodeId, null, default);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
            Assert.That(_controller.TempData["Error"], Is.EqualTo(PermissionLifecycleGuard.ApprovalRequiredMessage));
        });
        await _handler.DidNotReceiveWithAnyArgs().PublishAsync(default);
    }
}
