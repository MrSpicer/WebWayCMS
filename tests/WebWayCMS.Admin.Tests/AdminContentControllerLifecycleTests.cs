using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.Lifecycle;

/// <summary>With a lifecycle gate, every write action's 403 is the gate's guards' decision.</summary>
[TestFixture]
public class AdminContentControllerLifecycleTests
{
    private sealed class Upsert
    {
        public string? Title { get; set; }
    }

    private MvcHarness _harness = null!;
    private IAdminCrudHandler _handler = null!;
    private CapturingContentLifecycle _lifecycle = null!;
    private AdminContentController _controller = null!;
    private readonly Guid _node = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _harness = new MvcHarness();
        var registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("ct");
        _handler.UpsertViewPath.Returns("~/Upsert.cshtml");
        _handler.CreateEmptyUpsertViewModel().Returns(_ => new Upsert());
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);
        _handler.SupportsPublishing.Returns(true);
        _handler.SupportsVersionHistory.Returns(true);
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true, NodeId: _node));
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _handler.UnpublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _handler.RestoreVersionAsync(Arg.Any<Guid>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        registry.GetHandler("ct").Returns(_handler);
        registry.All.Returns([_handler]);

        _lifecycle = new CapturingContentLifecycle();
        _controller = new AdminContentController(
            registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(registry)), lifecycle: _lifecycle);
        // A role the handler's role rule would refuse: only the gate decides here.
        _harness.Configure(_controller, new[] { "Nobody" });
        _controller.Url = new Microsoft.AspNetCore.Mvc.Routing.UrlHelper(_controller.ControllerContext);
    }

    private ContentOperation Op(ContentLifecycleAction action, Guid? node) => new(action, "ct", node);

    [Test]
    public async Task WriteActions_Allowed_AskTheGateForTheirAction()
    {
        var parent = Guid.NewGuid();
        var version = Guid.NewGuid();

        await _controller.EditPost("ct", _node, default);
        await _controller.Delete("ct", _node, null, default);
        await _controller.Publish("ct", _node, null, default);
        await _controller.Unpublish("ct", _node, null, default);
        await _controller.ReorderRelated("ct", "List", parent, [_node], default);
        await _controller.RestoreVersion("ct", _node, version, null, null, default);
        await _controller.VersionDelete("ct", _node, version, null, default);

        Assert.That(_lifecycle.Authorized, Is.EqualTo(new[]
        {
            Op(ContentLifecycleAction.Save, _node),
            Op(ContentLifecycleAction.Delete, _node),
            Op(ContentLifecycleAction.Publish, _node),
            Op(ContentLifecycleAction.Unpublish, _node),
            Op(ContentLifecycleAction.Reorder, parent),
            Op(ContentLifecycleAction.Restore, _node),
            Op(ContentLifecycleAction.DeleteVersion, _node)
        }));
        await _handler.Received(1).PublishAsync(_node, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task WriteActions_Denied_AreForbidden_AndReachNoHandler()
    {
        _lifecycle.DenyReason = "No.";

        var results = new IActionResult[]
        {
            await _controller.EditPost("ct", _node, default),
            await _controller.Delete("ct", _node, null, default),
            await _controller.Publish("ct", _node, null, default),
            await _controller.Unpublish("ct", _node, null, default),
            await _controller.ReorderRelated("ct", "List", _node, [], default),
            await _controller.RestoreVersion("ct", _node, Guid.NewGuid(), null, null, default),
            await _controller.VersionDelete("ct", _node, Guid.NewGuid(), null, default)
        };

        Assert.That(results, Is.All.InstanceOf<ForbidResult>());
        Assert.That(_handler.ReceivedCalls().Select(c => c.GetMethodInfo().Name),
            Has.None.EqualTo(nameof(IAdminCrudHandler.SaveUpsertAsync))
                .And.None.EqualTo(nameof(IAdminCrudHandler.PublishAsync))
                .And.None.EqualTo(nameof(IAdminCrudHandler.TryDeleteAsync)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ACreate_IsAskedInTheParentAndForTheComponentItsFormNames(bool emptyId)
    {
        var parent = Guid.NewGuid();
        _handler.CreateTargetOf(Arg.Any<object>()).Returns((parent, "Widget"));

        await _controller.Create("ct", default);
        await _controller.EditPost("ct", emptyId ? Guid.Empty : null, default);
        _lifecycle.DenyReason = "Not there.";
        var form = await _controller.Create("ct", default);
        var post = await _controller.EditPost("ct", null, default);

        Assert.Multiple(() =>
        {
            Assert.That(_lifecycle.Authorized.Take(2), Is.EqualTo(new[]
            {
                new ContentOperation(ContentLifecycleAction.Save, "ct", ParentNodeId: parent),
                new ContentOperation(ContentLifecycleAction.Save, "ct", ComponentKey: "Widget", ParentNodeId: parent)
            }));
            Assert.That(form, Is.InstanceOf<ForbidResult>());
            Assert.That(post, Is.InstanceOf<ForbidResult>());
        });
        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task EditPost_SaveAndPublish_PublishDenied_KeepsTheDraftAndFlashes()
    {
        _lifecycle.DenyReason = "No.";
        _lifecycle.DenyOnly = [ContentLifecycleAction.Publish];

        var result = await _controller.EditPost("ct", _node, default, submitAction: "publish");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
            Assert.That(_controller.TempData["Error"], Is.EqualTo(AdminContentController.PublishDeniedMessage));
            Assert.That(_lifecycle.Authorized[^1], Is.EqualTo(Op(ContentLifecycleAction.Publish, _node)));
        });
        await _handler.Received(1).SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _handler.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
