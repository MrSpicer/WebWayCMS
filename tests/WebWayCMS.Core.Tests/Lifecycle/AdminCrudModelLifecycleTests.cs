using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.Lifecycle;

/// <summary>Every <see cref="ContentWriteHandler{TDto}"/> write runs through the lifecycle gate as one action.</summary>
[TestFixture]
public class AdminCrudModelLifecycleTests
{
    private const string Type = "minimal-crud";
    private const string Denied = "Not yours.";

    private IContentStore<ContentBlockDTO> _store = null!;
    private CapturingContentLifecycle _lifecycle = null!;
    private MinimalCrudModel _model = null!;
    private Guid _node;
    private Guid _version;

    [SetUp]
    public void SetUp()
    {
        _node = Guid.NewGuid();
        _version = Guid.NewGuid();
        _store = Substitute.For<IContentStore<ContentBlockDTO>>();
        _store.GetVersionAsync(_version, Arg.Any<CancellationToken>()).Returns(new ContentBlockDTO
        {
            VersionId = _version,
            Version = new ContentVersion { Id = _version, NodeId = _node }
        });
        _lifecycle = new CapturingContentLifecycle { DenyReason = Denied };
        _model = new MinimalCrudModel(_store, new ContentWriteServices(
            Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), _lifecycle));
    }

    private ContentOperation Op(ContentLifecycleAction action, Guid? node) => new(action, Type, node);

    [Test]
    public async Task SaveUpsertAsync_IsASave_OfTheModelsNode_OrNoneForACreate()
    {
        var created = await _model.SaveUpsertAsync(new ContentBlockUpsertViewModel { Title = "T", Content = "c" });
        var edited = await _model.SaveUpsertAsync(new ContentBlockUpsertViewModel { NodeId = _node, Title = "T", Content = "c" });

        Assert.Multiple(() =>
        {
            Assert.That(created, Is.EqualTo(new AdminSaveResult(false, Denied)));
            Assert.That(edited.Success, Is.False);
            Assert.That(_model.SaveUpsertCoreCalled, Is.False);
            Assert.That(_lifecycle.Runs, Is.EqualTo(new[]
            {
                Op(ContentLifecycleAction.Save, null), Op(ContentLifecycleAction.Save, _node)
            }));
        });
    }

    [Test]
    public void SaveUpsertAsync_NullModel_Throws()
        => Assert.That(() => _model.SaveUpsertAsync(null!), Throws.ArgumentNullException);

    [Test]
    public async Task PublishAndUnpublish_AreGated_AndDeniedTouchNothing()
    {
        var published = await _model.PublishAsync(_node);
        var unpublished = await _model.UnpublishAsync(_node);

        Assert.Multiple(() =>
        {
            Assert.That(published, Is.EqualTo(new AdminSaveResult(false, Denied)));
            Assert.That(unpublished, Is.EqualTo(new AdminSaveResult(false, Denied)));
            Assert.That(_lifecycle.Runs, Is.EqualTo(new[]
            {
                Op(ContentLifecycleAction.Publish, _node), Op(ContentLifecycleAction.Unpublish, _node)
            }));
        });
        await _store.DidNotReceiveWithAnyArgs().PublishAsync(default);
        await _store.DidNotReceiveWithAnyArgs().UnpublishAsync(default);
    }

    [Test]
    public async Task RestoreVersionAsync_IsARestoreOfTheVersionsNode_OrNoneForAnUnknownVersion()
    {
        var known = await _model.RestoreVersionAsync(_version);
        await _model.RestoreVersionAsync(Guid.NewGuid(), 3);

        Assert.Multiple(() =>
        {
            Assert.That(known, Is.EqualTo(new AdminSaveResult(false, Denied)));
            Assert.That(_lifecycle.Runs, Is.EqualTo(new[]
            {
                Op(ContentLifecycleAction.Restore, _node), Op(ContentLifecycleAction.Restore, null)
            }));
        });
        await _store.DidNotReceiveWithAnyArgs().RestoreAsync(default);
    }

    [Test]
    public async Task DeleteVersion_IsADeleteVersionOfTheVersionsNode_AndDeniedReturnsTheReason()
    {
        var tried = await _model.TryDeleteVersionAsync(_version);
        var deleted = await _model.DeleteVersionAsync(_version);

        Assert.Multiple(() =>
        {
            Assert.That(tried, Is.EqualTo((false, (string?)Denied)));
            Assert.That(deleted, Is.False);
            Assert.That(_lifecycle.Runs, Is.All.EqualTo(Op(ContentLifecycleAction.DeleteVersion, _node)));
        });
    }

    [Test]
    public async Task TryDeleteAsync_IsADelete_AndDeniedReturnsTheReason()
    {
        var result = await _model.TryDeleteAsync(_node);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)Denied, 0)));
            Assert.That(_lifecycle.Runs, Is.EqualTo(new[] { Op(ContentLifecycleAction.Delete, _node) }));
        });
    }

    [Test]
    public async Task ReorderAndMove_AreGated_UnderTheParentAndTheChild()
    {
        var parent = Guid.NewGuid();

        var reordered = await _model.ReorderRelatedAsync("List", parent, [_node]);
        var moved = await _model.MoveRelatedAsync("List", _node, parent, 0, null);

        Assert.Multiple(() =>
        {
            Assert.That(reordered, Is.EqualTo((false, (string?)Denied)));
            Assert.That(moved, Is.EqualTo((false, (string?)Denied)));
            Assert.That(_lifecycle.Runs, Is.EqualTo(new[]
            {
                Op(ContentLifecycleAction.Reorder, parent), Op(ContentLifecycleAction.Move, _node)
            }));
        });
    }

    [Test]
    public async Task Allowed_RunsTheWork()
    {
        _lifecycle.DenyReason = null;
        _store.PublishAsync(_node, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true, NodeId: _node));

        var result = await _model.PublishAsync(_node);

        Assert.That(result.Success, Is.True);
    }
}
