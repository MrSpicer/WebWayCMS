using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests.Scheduling;

[TestFixture]
public class ContentStoreScheduleTests
{
    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private ContentStore<ContentBlockDTO> NewStore(CmsDbContext? ctx = null)
        => TestStore.Create<ContentBlockDTO>(ctx ?? TestContexts.Cms(_db), "contentblocks",
            hooks: new ContentStoreHooks([new ScheduledPublishRule()], []));

    private async Task<Guid> CreateDraftAsync(DateTime? end = null, DateTime? start = null)
    {
        var dto = new ContentBlockDTO
        {
            Content = "c",
            Version = new ContentVersion { Title = "T", PublishStartUtc = start, PublishEndUtc = end, Node = new ContentNode() }
        };
        await NewStore().SaveDraftAsync(dto, null);
        return dto.Version.Node.Id;
    }

    [Test]
    public async Task PublishAsync_EndDatePassed_IsRefused_AndNothingGoesLive()
    {
        var nodeId = await CreateDraftAsync(DateTime.UtcNow.AddMinutes(-1));

        var result = await NewStore().PublishAsync(nodeId);

        var draft = await NewStore().GetCurrentDraftAsync(nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(ScheduledPublishRule.ExpiredEndDateMessage));
            Assert.That(draft!.Version.State, Is.EqualTo(ContentVersionState.Draft));
        });
    }

    [Test]
    public async Task PublishAsync_DraftWaitingOnItsStart_IsNotPublishedNow()
    {
        var start = DateTime.UtcNow.AddHours(1);
        var nodeId = await CreateDraftAsync(start: start);

        var result = await NewStore().PublishAsync(nodeId);

        var draft = await NewStore().GetCurrentDraftAsync(nodeId);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo(Services.Scheduling.ContentScheduleQueries.ScheduledPublishMessage(start)));
            Assert.That(draft!.Version.State, Is.EqualTo(ContentVersionState.Draft));
        });
    }

    [Test]
    public async Task PublishAsync_EndDateAhead_Publishes()
    {
        var nodeId = await CreateDraftAsync(DateTime.UtcNow.AddHours(1));

        var result = await NewStore().PublishAsync(nodeId);

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public async Task RevertPublishAsync_ClearsThePublishStamp()
    {
        var nodeId = await CreateDraftAsync();
        var publish = await NewStore().PublishAsync(nodeId);
        Assert.That((await NewStore().GetCurrentDraftAsync(nodeId))!.Version.PublishedUtc, Is.Not.Null);

        await NewStore().RevertPublishAsync(nodeId, publish.VersionId, publish.DisplacedVersionId);

        var draft = (await NewStore().GetCurrentDraftAsync(nodeId))!.Version;
        Assert.Multiple(() =>
        {
            Assert.That(draft.State, Is.EqualTo(ContentVersionState.Draft));
            Assert.That(draft.PublishedUtc, Is.Null);
            Assert.That(draft.PublishedBy, Is.Null);
        });
    }
}
