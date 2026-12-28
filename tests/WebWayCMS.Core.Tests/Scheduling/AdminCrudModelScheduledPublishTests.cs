using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.Scheduling;

/// <summary>A publish of a draft waiting on its publication date schedules it instead; the end must follow the start.</summary>
[TestFixture]
public class AdminCrudModelScheduledPublishTests
{
    private IContentStore<ContentBlockDTO> _store = null!;
    private MinimalCrudModel _model = null!;
    private Guid _node;

    [SetUp]
    public void SetUp()
    {
        _node = Guid.NewGuid();
        _store = Substitute.For<IContentStore<ContentBlockDTO>>();
        _store.PublishAsync(_node, Arg.Any<CancellationToken>()).Returns(new ContentWriteResult(true, NodeId: _node));
        _model = new MinimalCrudModel(_store, new ContentWriteServices(
            Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), new CapturingContentLifecycle(),
            hooks: new ContentStoreHooks([new ScheduledPublishRule()], [])));
    }

    private void CurrentDraft(DateTime? start)
        => _store.GetCurrentDraftAsync(_node, Arg.Any<CancellationToken>()).Returns(new ContentBlockDTO
        {
            Version = new ContentVersion
            {
                NodeId = _node, IsCurrentDraft = true, State = ContentVersionState.Draft,
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5), PublishStartUtc = start
            }
        });

    [Test]
    public async Task PublishAsync_DraftWaitingOnItsStart_AnswersScheduled_AndPublishesNothing()
    {
        var start = DateTime.UtcNow.AddHours(2);
        CurrentDraft(start);

        var result = await _model.PublishAsync(_node);

        Assert.That(result, Is.EqualTo(new AdminSaveResult(true, ContentScheduleQueries.ScheduledPublishMessage(start), NodeId: _node)));
        await _store.DidNotReceiveWithAnyArgs().PublishAsync(default);
    }

    [Test]
    public async Task PublishAsync_DraftWaitingOnItsStart_ReportsTheVersionItScheduled()
    {
        _store.GetCurrentDraftAsync(_node, Arg.Any<CancellationToken>()).Returns(new ContentBlockDTO
        {
            Version = new ContentVersion
            {
                NodeId = _node, VersionNumber = 6, IsCurrentDraft = true, State = ContentVersionState.Draft,
                CreatedUtc = DateTime.UtcNow.AddMinutes(-5), PublishStartUtc = DateTime.UtcNow.AddHours(2)
            }
        });

        using var saved = SavedVersionScope.Begin();
        await _model.PublishAsync(_node);

        Assert.That(saved.NumberOf(_node, default), Is.EqualTo(6));
    }

    [Test]
    public async Task PublishAsync_NoScheduleOrNoDraft_PublishesNow()
    {
        CurrentDraft(null);
        var unscheduled = await _model.PublishAsync(_node);
        _store.GetCurrentDraftAsync(_node, Arg.Any<CancellationToken>()).Returns((ContentBlockDTO?)null);
        var noDraft = await _model.PublishAsync(_node);

        Assert.That(unscheduled.Success && noDraft.Success, Is.True);
        await _store.Received(2).PublishAsync(_node, Arg.Any<CancellationToken>());
    }

    [TestCase(0, TestName = "SaveUpsertAsync_EndEqualToStart_IsRefused")]
    [TestCase(-60, TestName = "SaveUpsertAsync_EndBeforeStart_IsRefused")]
    public async Task SaveUpsertAsync_EndNotAfterStart_IsRefusedOnTheEndField(int endMinutesAfterStart)
    {
        var start = DateTime.UtcNow.AddDays(-1);

        var result = await _model.SaveUpsertAsync(new ContentBlockUpsertViewModel
        {
            Title = "T", Content = "c", PublicationDate = start, PublicationEndDate = start.AddMinutes(endMinutesAfterStart)
        });

        Assert.That(result, Is.EqualTo(new AdminSaveResult(false, MinimalCrudModel.EndBeforeStartMessage, "PublicationEndDate")));
        Assert.That(_model.SaveUpsertCoreCalled, Is.False);
    }
}
