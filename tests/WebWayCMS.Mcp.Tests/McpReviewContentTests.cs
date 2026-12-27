using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Mcp.Tests;

/// <summary><c>review_content</c>: submit, approve or reject a draft through the type's handler, checked by the gate.</summary>
[TestFixture]
public class McpReviewContentTests
{
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _blocks = null!;
    private IContentLifecycle _lifecycle = null!;
    private ContentGuardDecision _decision = ContentGuardDecision.Allow;

    [SetUp]
    public void SetUp()
    {
        _decision = ContentGuardDecision.Allow;
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _blocks = Substitute.For<IAdminCrudHandler>();
        _blocks.ContentType.Returns("contentblocks");
        _blocks.SupportsPublishing.Returns(true);
        _blocks.ReviewAsync(Arg.Any<Guid>(), Arg.Any<ContentLifecycleAction>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("contentblocks").Returns(_blocks);
        _registry.All.Returns([_blocks]);
        _lifecycle = Substitute.For<IContentLifecycle>();
        _lifecycle.AuthorizeAsync(Arg.Any<ContentOperation>(), Arg.Any<CancellationToken>()).Returns(_ => _decision);
    }

    private ContentToolset Content() => Toolsets.Content(_registry, [_blocks], TestCaller.Admin, lifecycle: _lifecycle);

    [TestCase("submit", ContentLifecycleAction.Submit)]
    [TestCase(" Approve ", ContentLifecycleAction.Approve)]
    [TestCase("REJECT", ContentLifecycleAction.Reject)]
    public async Task ReviewContent_RunsTheAction_WithTheReason(string posted, ContentLifecycleAction action)
    {
        var id = Guid.NewGuid();

        var result = await Content().ReviewContent("contentblocks", id, posted, "why");

        Assert.That(result.Success, Is.True);
        await _lifecycle.Received(1).AuthorizeAsync(new ContentOperation(action, "contentblocks", id), Arg.Any<CancellationToken>());
        await _blocks.Received(1).ReviewAsync(id, action, "why", Arg.Any<CancellationToken>());
    }

    [TestCase("publish")]
    [TestCase(null)]
    public void ReviewContent_UnknownAction_IsRefused(string? posted)
        => Assert.That(() => Content().ReviewContent("contentblocks", Guid.NewGuid(), posted!),
            Throws.TypeOf<McpException>().With.Message.Contains("use submit, approve or reject"));

    [Test]
    public async Task ReviewContent_Denied_NamesTheAction()
    {
        _decision = ContentGuardDecision.Deny("No.");

        Assert.That(() => Content().ReviewContent("contentblocks", Guid.NewGuid(), "approve"),
            Throws.TypeOf<McpException>().With.Message.EqualTo("You do not have permission to approve 'contentblocks' content."));
        await _blocks.DidNotReceiveWithAnyArgs().ReviewAsync(default, default);
    }

    [Test]
    public void ReviewContent_ATypeWithoutPublishing_IsRefused()
    {
        _blocks.SupportsPublishing.Returns(false);

        Assert.That(() => Content().ReviewContent("contentblocks", Guid.NewGuid(), "submit"),
            Throws.TypeOf<McpException>().With.Message.Contains("does not support review"));
    }

    [Test]
    public void PublishContent_ADraftAwaitingApproval_SaysSo()
    {
        _decision = ContentGuardDecision.Deny(PermissionLifecycleGuard.ApprovalRequiredMessage);

        Assert.That(() => Content().PublishContent("contentblocks", Guid.NewGuid()),
            Throws.TypeOf<McpException>().With.Message.EqualTo(PermissionLifecycleGuard.ApprovalRequiredMessage));
    }
}
