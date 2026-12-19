using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.Scheduling;

/// <summary>Setting a future publication date or end date needs the right to publish (the gate's Publish answer).</summary>
[TestFixture]
public class AdminCrudModelScheduleTests
{
    private IContentStore<ContentBlockDTO> _store = null!;
    private CapturingContentLifecycle _lifecycle = null!;
    private MinimalCrudModel _model = null!;
    private Guid _node;

    private static DateTime Future => DateTime.UtcNow.AddDays(1);
    private static DateTime Past => DateTime.UtcNow.AddDays(-1);

    [SetUp]
    public void SetUp()
    {
        _node = Guid.NewGuid();
        _store = Substitute.For<IContentStore<ContentBlockDTO>>();
        _lifecycle = new CapturingContentLifecycle { DenyReason = "no", DenyOnly = [ContentLifecycleAction.Publish] };
        _model = new MinimalCrudModel(_store, new ContentWriteServices(
            Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), _lifecycle));
    }

    private void CurrentDraft(DateTime? start, DateTime? end)
        => _store.GetCurrentDraftAsync(_node, Arg.Any<CancellationToken>()).Returns(new ContentBlockDTO
        {
            Version = new ContentVersion { NodeId = _node, PublishStartUtc = start, PublishEndUtc = end }
        });

    private ContentBlockUpsertViewModel Edit(DateTime? start, DateTime? end)
        => new() { NodeId = _node, Title = "T", Content = "c", PublicationDate = start, PublicationEndDate = end };

    [Test]
    public async Task Create_WithAFutureStart_WithoutPublishRights_IsRefusedOnTheStartField()
    {
        var result = await _model.SaveUpsertAsync(new ContentBlockUpsertViewModel { Title = "T", Content = "c", PublicationDate = Future });

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(new AdminSaveResult(false, MinimalCrudModel.ScheduleDeniedMessage, "PublicationDate")));
            Assert.That(_model.SaveUpsertCoreCalled, Is.False);
            Assert.That(_lifecycle.Authorized, Is.EqualTo(new[] { new ContentOperation(ContentLifecycleAction.Publish, "minimal-crud", null) }));
        });
    }

    [Test]
    public async Task Edit_ChangingTheEndToTheFuture_WithoutPublishRights_IsRefusedOnTheEndField()
    {
        var start = Future;
        CurrentDraft(start, null);

        var result = await _model.SaveUpsertAsync(Edit(start, Future.AddDays(1)));

        Assert.Multiple(() =>
        {
            Assert.That(result.ErrorField, Is.EqualTo("PublicationEndDate"));
            Assert.That(_lifecycle.Authorized.Single(), Is.EqualTo(new ContentOperation(ContentLifecycleAction.Publish, "minimal-crud", _node)));
        });
    }

    [Test]
    public async Task Edit_KeepingTheFutureDates_IsNotChecked()
    {
        var (start, end) = (Future, Future.AddDays(1));
        CurrentDraft(start, end);

        var keptBoth = await _model.SaveUpsertAsync(Edit(start, end));
        var keptStart = await _model.SaveUpsertAsync(Edit(start, null));

        Assert.Multiple(() =>
        {
            Assert.That(keptBoth.Success, Is.True);
            Assert.That(keptStart.Success, Is.True);
            Assert.That(_lifecycle.Authorized, Is.Empty);
        });
    }

    [Test]
    public async Task PastOrNoDates_AreDisplayDates_AndNotChecked()
    {
        var past = await _model.SaveUpsertAsync(Edit(Past, Past));
        var none = await _model.SaveUpsertAsync(Edit(null, null));
        var notContent = await _model.SaveUpsertAsync(new object());

        Assert.Multiple(() =>
        {
            Assert.That(past.Success && none.Success && notContent.Success, Is.True);
            Assert.That(_lifecycle.Authorized, Is.Empty);
        });
        await _store.DidNotReceiveWithAnyArgs().GetCurrentDraftAsync(default);
    }

    [Test]
    public async Task Edit_OfAnItemWithNoCurrentDraft_ComparesWithNoDates()
    {
        var result = await _model.SaveUpsertAsync(Edit(Past, Future));

        Assert.That(result.ErrorField, Is.EqualTo("PublicationEndDate"));
    }

    [Test]
    public async Task FutureDates_WithPublishRights_Save()
    {
        _lifecycle.DenyOnly = [ContentLifecycleAction.Delete];

        var result = await _model.SaveUpsertAsync(Edit(Future, Future.AddDays(1)));

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(_model.SaveUpsertCoreCalled, Is.True);
            Assert.That(_lifecycle.Authorized, Has.Count.EqualTo(1));
        });
    }
}
