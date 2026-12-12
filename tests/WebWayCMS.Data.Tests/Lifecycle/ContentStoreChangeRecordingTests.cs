using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>Every successful <see cref="ContentStore{T}"/> write is reported to the lifecycle gate's recorder.</summary>
[TestFixture]
public class ContentStoreChangeRecordingTests
{
    private const string Type = "contentblocks";

    private CmsDbContext _ctx = null!;
    private IContentChangeRecorder _recorder = null!;
    private List<ContentChange> _changes = null!;
    private ContentStore<ContentBlockDTO> _store = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        _changes = [];
        _recorder = Substitute.For<IContentChangeRecorder>();
        _recorder.RecordAsync(Arg.Do<ContentChange>(_changes.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _store = new ContentStore<ContentBlockDTO>(
            _ctx,
            new TestReadContext(ContentReadMode.Published),
            new ChangeSetScope(_ctx, new DefaultContentUserContext()),
            new DefaultContentUserContext(),
            Type,
            recorder: _recorder);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static ContentBlockDTO NewBlock() => new()
    {
        Content = "c",
        Version = new ContentVersion { Title = "T", Slug = "", Node = new ContentNode() }
    };

    private async Task<(Guid NodeId, Guid VersionId)> CreateAsync()
    {
        var result = await _store.SaveDraftAsync(NewBlock(), null);
        return (result.NodeId, result.VersionId);
    }

    private ContentChangeKind[] Kinds() => _changes.Select(c => c.Kind).ToArray();

    [Test]
    public async Task SaveDraftAsync_RecordsCreated_ThenEdited_WithTheTypeVersionAndChangeSet()
    {
        var (nodeId, firstVersion) = await CreateAsync();
        var draft = (await _store.GetCurrentDraftAsync(nodeId))!;
        var edit = await _store.SaveDraftAsync(draft with { Content = "changed" }, draft.Version.VersionNumber);

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(), Is.EqualTo(new[] { ContentChangeKind.Created, ContentChangeKind.Edited }));
            Assert.That(_changes[0].NodeId, Is.EqualTo(nodeId));
            Assert.That(_changes[0].VersionId, Is.EqualTo(firstVersion));
            Assert.That(_changes[0].ContentTypeKey, Is.EqualTo(Type));
            Assert.That(_changes[0].ChangeSetId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(_changes[1].VersionId, Is.EqualTo(edit.VersionId));
        });
    }

    [Test]
    public async Task SaveDraftAsync_Refused_RecordsNothing()
    {
        var (nodeId, _) = await CreateAsync();
        _changes.Clear();
        var draft = (await _store.GetCurrentDraftAsync(nodeId))!;

        var result = await _store.SaveDraftAsync(draft with { Content = "x" }, expectedVersionNumber: 99);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(_changes, Is.Empty);
        });
    }

    [Test]
    public async Task PublishAsync_RecordsPublished_ButNotForWhatIsAlreadyLive()
    {
        var (nodeId, _) = await CreateAsync();

        await _store.PublishAsync(nodeId);
        await _store.PublishAsync(nodeId);

        Assert.That(Kinds(), Is.EqualTo(new[] { ContentChangeKind.Created, ContentChangeKind.Published }));
    }

    [Test]
    public async Task UnpublishAsync_RecordsUnpublished_OnlyWhenSomethingWasLive()
    {
        var (nodeId, _) = await CreateAsync();
        await _store.UnpublishAsync(nodeId); // never live: nothing to report
        await _store.PublishAsync(nodeId);
        await _store.UnpublishAsync(nodeId); // the live draft goes back to Draft

        Assert.That(Kinds(), Is.EqualTo(new[]
        {
            ContentChangeKind.Created, ContentChangeKind.Published, ContentChangeKind.Unpublished
        }));
    }

    [Test]
    public async Task UnpublishAsync_LiveVersionBehindADraft_RecordsUnpublished()
    {
        var (nodeId, _) = await CreateAsync();
        await _store.PublishAsync(nodeId);
        var live = (await _store.GetCurrentDraftAsync(nodeId))!;
        await _store.SaveDraftAsync(live with { Content = "draft" }, live.Version.VersionNumber);

        await _store.UnpublishAsync(nodeId);

        Assert.That(Kinds().Last(), Is.EqualTo(ContentChangeKind.Unpublished));
    }

    [Test]
    public async Task RevertPublishAsync_RecordsPublishReverted()
    {
        var (nodeId, _) = await CreateAsync();
        var publish = await _store.PublishAsync(nodeId);

        await _store.RevertPublishAsync(nodeId, publish.VersionId, publish.DisplacedVersionId);

        Assert.That(Kinds().Last(), Is.EqualTo(ContentChangeKind.PublishReverted));
    }

    [Test]
    public async Task RestoreAsync_RecordsRestored()
    {
        var (nodeId, firstVersion) = await CreateAsync();
        var draft = (await _store.GetCurrentDraftAsync(nodeId))!;
        await _store.SaveDraftAsync(draft with { Content = "v2" }, draft.Version.VersionNumber);

        await _store.RestoreAsync(firstVersion);

        Assert.That(Kinds().Last(), Is.EqualTo(ContentChangeKind.Restored));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DeleteAsync_RecordsDeleted_WithNoVersion(bool softDelete)
    {
        var (nodeId, _) = await CreateAsync();

        await _store.DeleteAsync(nodeId, softDelete);

        Assert.Multiple(() =>
        {
            Assert.That(_changes.Last().Kind, Is.EqualTo(ContentChangeKind.Deleted));
            Assert.That(_changes.Last().VersionId, Is.EqualTo(Guid.Empty));
        });
    }

    [Test]
    public async Task DeleteVersionAsync_RecordsVersionDeleted()
    {
        var (nodeId, firstVersion) = await CreateAsync();
        var draft = (await _store.GetCurrentDraftAsync(nodeId))!;
        await _store.SaveDraftAsync(draft with { Content = "v2" }, draft.Version.VersionNumber);

        await _store.DeleteVersionAsync(firstVersion);

        Assert.Multiple(() =>
        {
            Assert.That(_changes.Last().Kind, Is.EqualTo(ContentChangeKind.VersionDeleted));
            Assert.That(_changes.Last().VersionId, Is.EqualTo(firstVersion));
        });
    }

    [Test]
    public async Task CreateWithNodeIdAsync_RecordsCreated()
    {
        var nodeId = Guid.NewGuid();

        await _store.CreateWithNodeIdAsync(NewBlock(), nodeId);

        Assert.Multiple(() =>
        {
            Assert.That(Kinds(), Is.EqualTo(new[] { ContentChangeKind.Created }));
            Assert.That(_changes[0].NodeId, Is.EqualTo(nodeId));
        });
    }
}
