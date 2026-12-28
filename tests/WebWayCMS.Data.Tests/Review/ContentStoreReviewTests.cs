using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Review;

/// <summary><see cref="ContentStore{T}.ReviewAsync"/>: the current draft moves between Draft, InReview and Approved in place.</summary>
[TestFixture]
public class ContentStoreReviewTests
{
    private const string Type = "contentblocks";

    private CmsDbContext _ctx = null!;
    private List<ContentChange> _changes = null!;
    private ContentStore<ContentBlockDTO> _store = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        _changes = [];
        var recorder = Substitute.For<IContentChangeRecorder>();
        recorder.RecordAsync(Arg.Do<ContentChange>(_changes.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _store = new ContentStore<ContentBlockDTO>(
            _ctx,
            new TestReadContext(ContentReadMode.Published),
            new ChangeSetScope(_ctx, new DefaultContentUserContext()),
            new DefaultContentUserContext(),
            Type,
            recorder: recorder);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private async Task<Guid> CreateAsync(string? note = null)
    {
        var block = new ContentBlockDTO
        {
            Content = "c",
            Version = new ContentVersion { Title = "T", Slug = "", Node = new ContentNode() }
        };
        var nodeId = (await _store.SaveDraftAsync(block, null)).NodeId;
        (await _ctx.Set<ContentVersion>().SingleAsync(v => v.NodeId == nodeId)).ChangeNote = note;
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();
        return nodeId;
    }

    private Task<ContentVersion> DraftAsync(Guid nodeId)
        => _ctx.Set<ContentVersion>().AsNoTracking().SingleAsync(v => v.NodeId == nodeId && v.IsCurrentDraft);

    [Test]
    public async Task ReviewAsync_Submit_PutsTheDraftInReview_InPlace_AndRecordsSubmitted()
    {
        var nodeId = await CreateAsync();
        var before = await DraftAsync(nodeId);

        var result = await _store.ReviewAsync(nodeId, ContentLifecycleAction.Submit);

        var after = await DraftAsync(nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.VersionId, Is.EqualTo(before.Id));
            Assert.That(result.NodeId, Is.EqualTo(nodeId));
            Assert.That(after.Id, Is.EqualTo(before.Id), "no new version");
            Assert.That(after.State, Is.EqualTo(ContentVersionState.InReview));
            Assert.That(_changes.Last().Kind, Is.EqualTo(ContentChangeKind.Submitted));
        });
    }

    [Test]
    public async Task ReviewAsync_Approve_FromDraftOrInReview_ApprovesAndRecordsApproved()
    {
        var direct = await CreateAsync();
        var reviewed = await CreateAsync();
        await _store.ReviewAsync(reviewed, ContentLifecycleAction.Submit);

        var first = await _store.ReviewAsync(direct, ContentLifecycleAction.Approve);
        var second = await _store.ReviewAsync(reviewed, ContentLifecycleAction.Approve);

        Assert.Multiple(async () =>
        {
            Assert.That(first.Success && second.Success, Is.True);
            Assert.That((await DraftAsync(direct)).State, Is.EqualTo(ContentVersionState.Approved));
            Assert.That((await DraftAsync(reviewed)).State, Is.EqualTo(ContentVersionState.Approved));
            Assert.That(_changes.Last().Kind, Is.EqualTo(ContentChangeKind.Approved));
        });
    }

    [Test]
    public async Task ReviewAsync_Reject_SendsBackToDraft_WithTheReasonAfterTheChangeNote()
    {
        var nodeId = await CreateAsync("Fixed typos");
        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Submit);

        var result = await _store.ReviewAsync(nodeId, ContentLifecycleAction.Reject, "  Wrong tone ");

        var draft = await DraftAsync(nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(draft.State, Is.EqualTo(ContentVersionState.Draft));
            Assert.That(draft.ChangeNote, Is.EqualTo("Fixed typos — Rejected: Wrong tone"));
            Assert.That(_changes.Last().Kind, Is.EqualTo(ContentChangeKind.Rejected));
        });
    }

    [Test]
    public async Task ReviewAsync_Reject_WithoutANote_KeepsOnlyTheReason()
    {
        var nodeId = await CreateAsync();
        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Approve);

        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Reject, "Not yet");

        Assert.That((await DraftAsync(nodeId)).ChangeNote, Is.EqualTo("Rejected: Not yet"));
    }

    [Test]
    public async Task ReviewAsync_Reject_WithoutAReason_KeepsTheChangeNote()
    {
        var nodeId = await CreateAsync("Fixed typos");
        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Approve);

        var result = await _store.ReviewAsync(nodeId, ContentLifecycleAction.Reject, "   ");

        var draft = await DraftAsync(nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(draft.State, Is.EqualTo(ContentVersionState.Draft));
            Assert.That(draft.ChangeNote, Is.EqualTo("Fixed typos"));
        });
    }

    [TestCase(ContentLifecycleAction.Submit, ContentStore<ContentBlockDTO>.NotSubmittableMessage)]
    [TestCase(ContentLifecycleAction.Approve, ContentStore<ContentBlockDTO>.NotApprovableMessage)]
    public async Task ReviewAsync_FromTheWrongState_FailsAndRecordsNothing(ContentLifecycleAction action, string message)
    {
        var nodeId = await CreateAsync();
        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Approve);
        _changes.Clear();

        var result = await _store.ReviewAsync(nodeId, action);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(message));
            Assert.That((await DraftAsync(nodeId)).State, Is.EqualTo(ContentVersionState.Approved));
            Assert.That(_changes, Is.Empty);
        });
    }

    [Test]
    public async Task ReviewAsync_RejectADraft_Fails()
    {
        var nodeId = await CreateAsync();

        var result = await _store.ReviewAsync(nodeId, ContentLifecycleAction.Reject, "no");

        Assert.That(result.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.NotRejectableMessage));
    }

    [Test]
    public async Task ReviewAsync_APublishedItem_HasNoDraftToReview()
    {
        var nodeId = await CreateAsync();
        await _store.PublishAsync(nodeId);

        var result = await _store.ReviewAsync(nodeId, ContentLifecycleAction.Submit);

        Assert.That(result.ErrorMessage, Is.EqualTo(ContentStore<ContentBlockDTO>.NotSubmittableMessage));
    }

    [Test]
    public async Task ReviewAsync_UnknownItem_FailsNotFound()
    {
        var result = await _store.ReviewAsync(Guid.NewGuid(), ContentLifecycleAction.Submit);

        Assert.That(result.ErrorMessage, Is.EqualTo("Content item not found."));
    }

    [Test]
    public void ReviewAsync_NotAReviewAction_Throws()
        => Assert.That(() => _store.ReviewAsync(Guid.NewGuid(), ContentLifecycleAction.Publish), Throws.TypeOf<ArgumentOutOfRangeException>());

    [Test]
    public async Task PublishAsync_AnApprovedDraft_GoesLive()
    {
        var nodeId = await CreateAsync();
        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Approve);

        var result = await _store.PublishAsync(nodeId);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That((await DraftAsync(nodeId)).State, Is.EqualTo(ContentVersionState.Published));
        });
    }

    [Test]
    public async Task UnpublishAsync_ALiveItemWithADraftInReview_ArchivesTheLiveVersion_AndKeepsTheDraftInReview()
    {
        var nodeId = await CreateAsync();
        await _store.PublishAsync(nodeId);
        var live = (await _store.GetCurrentDraftAsync(nodeId))!;
        await _store.SaveDraftAsync(live with { Content = "next" }, live.Version.VersionNumber);
        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Submit);

        var result = await _store.UnpublishAsync(nodeId);

        var versions = await _ctx.Set<ContentVersion>().AsNoTracking().Where(v => v.NodeId == nodeId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(versions.Single(v => v.IsCurrentDraft).State, Is.EqualTo(ContentVersionState.InReview));
            Assert.That(versions.Any(v => v.State == ContentVersionState.Published), Is.False);
        });
    }

    [Test]
    public async Task SaveDraftAsync_OfAnApprovedDraft_StartsANewDraft()
    {
        var nodeId = await CreateAsync();
        await _store.ReviewAsync(nodeId, ContentLifecycleAction.Approve);
        var draft = (await _store.GetCurrentDraftAsync(nodeId))!;

        await _store.SaveDraftAsync(draft with { Content = "changed" }, draft.Version.VersionNumber);

        Assert.That((await DraftAsync(nodeId)).State, Is.EqualTo(ContentVersionState.Draft));
    }
}
