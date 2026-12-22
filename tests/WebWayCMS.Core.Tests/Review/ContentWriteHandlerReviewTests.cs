using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.Review;

/// <summary>The write handler's review actions and the draft a widget edit opens.</summary>
[TestFixture]
public class ContentWriteHandlerReviewTests
{
    private IContentStore<ContentBlockDTO> _store = null!;
    private IChangeSetScope _scope = null!;
    private CapturingContentLifecycle _lifecycle = null!;
    private MinimalCrudModel _model = null!;
    private readonly Guid _node = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentStore<ContentBlockDTO>>();
        _scope = Substitute.For<IChangeSetScope>();
        _lifecycle = new CapturingContentLifecycle();
        _model = new MinimalCrudModel(_store, new ContentWriteServices(
            _scope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), _lifecycle));
    }

    private static ContentBlockDTO Draft(ContentVersionState state) => new()
    {
        Content = "c",
        Version = new ContentVersion { NodeId = Guid.NewGuid(), State = state, VersionNumber = 4 }
    };

    [TestCase(ContentLifecycleAction.Submit)]
    [TestCase(ContentLifecycleAction.Approve)]
    [TestCase(ContentLifecycleAction.Reject)]
    public async Task ReviewAsync_IsGatedAsTheAction_AndHandsTheStoreTheReason(ContentLifecycleAction action)
    {
        _store.ReviewAsync(_node, action, "why", Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, VersionId: Guid.NewGuid(), NodeId: _node));

        var result = await _model.ReviewAsync(_node, action, "why");

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(new AdminSaveResult(true)));
            Assert.That(_lifecycle.Runs, Is.EqualTo(new[] { new ContentOperation(action, "minimal-crud", _node) }));
        });
    }

    [Test]
    public async Task ReviewAsync_Denied_TouchesNothing()
    {
        _lifecycle.DenyReason = "No.";

        var result = await _model.ReviewAsync(_node, ContentLifecycleAction.Approve);

        Assert.That(result, Is.EqualTo(new AdminSaveResult(false, "No.")));
        await _store.DidNotReceiveWithAnyArgs().ReviewAsync(default, default);
    }

    [Test]
    public async Task ReviewAsync_AStoreRefusal_IsTheResult()
    {
        _store.ReviewAsync(_node, ContentLifecycleAction.Submit, null, Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(false, "Only a draft can be submitted for approval."));

        var result = await _model.ReviewAsync(_node, ContentLifecycleAction.Submit);

        Assert.That(result.ErrorMessage, Is.EqualTo("Only a draft can be submitted for approval."));
    }

    [Test]
    public void ReviewAsync_NotAReviewAction_Throws()
        => Assert.That(() => _model.ReviewAsync(_node, ContentLifecycleAction.Publish), Throws.TypeOf<ArgumentOutOfRangeException>());

    [TestCase(ContentVersionState.Published)]
    [TestCase(ContentVersionState.InReview)]
    [TestCase(ContentVersionState.Approved)]
    public async Task OpenDraftForReviewAsync_SavesACopyOfTheCurrentDraft_NotedWithTheChange(ContentVersionState state)
    {
        var current = Draft(state);
        _store.GetCurrentDraftAsync(_node, Arg.Any<CancellationToken>()).Returns(current);
        _store.SaveDraftAsync(current, 4, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true));

        await _model.OpenDraftForReviewAsync(_node, "Added Text to Main");

        Received.InOrder(() =>
        {
            _scope.UseChangeNote("Added Text to Main");
            _store.SaveDraftAsync(current, 4, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task OpenDraftForReviewAsync_AnUnapprovedDraftOrNoItem_SavesNothing()
    {
        _store.GetCurrentDraftAsync(_node, Arg.Any<CancellationToken>()).Returns(Draft(ContentVersionState.Draft));

        await _model.OpenDraftForReviewAsync(_node, "n");
        await _model.OpenDraftForReviewAsync(Guid.NewGuid(), "n");

        await _store.DidNotReceiveWithAnyArgs().SaveDraftAsync(default!, default);
    }

    [Test]
    public void OpenDraftForReviewAsync_AFailedSave_Throws()
    {
        var current = Draft(ContentVersionState.Published);
        _store.GetCurrentDraftAsync(_node, Arg.Any<CancellationToken>()).Returns(current);
        _store.SaveDraftAsync(current, 4, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(false, "stale"));

        Assert.That(() => _model.OpenDraftForReviewAsync(_node, "n"), Throws.InvalidOperationException.With.Message.EqualTo("stale"));
    }
}
