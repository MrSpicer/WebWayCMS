using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Mapping;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>The write handler asks the field guard before a save and a restore, and stops on its refusal.</summary>
[TestFixture]
public class WriteHandlerFieldRuleTests
{
    private static readonly Guid Node = Guid.NewGuid();
    private IContentStore<FixtureFaqDTO> _store = null!;
    private IContentFieldGuard _fields = null!;
    private FixtureFaqModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile(new FixtureFaqProfile())).CreateMapper();
        _store = Substitute.For<IContentStore<FixtureFaqDTO>>();
        _store.GetCurrentDraftAsync(Node, Arg.Any<CancellationToken>())
            .Returns(new FixtureFaqDTO { Answer = "old", Version = new ContentVersion { NodeId = Node, VersionNumber = 2, Title = "Q" } });
        _fields = Substitute.For<IContentFieldGuard>();
        _fields.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs("You are not allowed to change Answer.");
        _model = new FixtureFaqModel(_store, mapper,
            new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), fields: _fields));
    }

    [Test]
    public async Task SaveUpsertAsync_AnEdit_ComparesWithTheCurrentDraft_AndStopsOnARefusal()
    {
        var model = new FixtureFaqUpsertViewModel { NodeId = Node, Title = "Q", Answer = "new", FaqTopicId = Guid.NewGuid(), ExpectedVersionNumber = 2 };

        var result = await _model.SaveUpsertAsync(model);

        Assert.That(result.Success, Is.False);
        Assert.That(result.ErrorMessage, Is.EqualTo("You are not allowed to change Answer."));
        await _fields.Received(1).RefusalAsync("faqs", Node, Arg.Is<object?>(o => o as FixtureFaqUpsertViewModel != null && ((FixtureFaqUpsertViewModel)o).Answer == "old"), model, Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().SaveDraftAsync(default!, default, default);
    }

    [Test]
    public async Task SaveUpsertAsync_ACreate_ComparesWithTheEmptyForm_AndSavesWhenAllowed()
    {
        _fields.RefusalAsync(default!, default, default, default!, default).ReturnsForAnyArgs((string?)null);
        _store.SaveDraftAsync(Arg.Any<FixtureFaqDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: Node));
        var model = new FixtureFaqUpsertViewModel { Title = "Q", Answer = "a", FaqTopicId = Guid.NewGuid() };

        var result = await _model.SaveUpsertAsync(model);

        Assert.That(result.Success, Is.True);
        await _fields.Received(1).RefusalAsync("faqs", null, Arg.Is<object?>(o => o as FixtureFaqUpsertViewModel != null && ((FixtureFaqUpsertViewModel)o).Answer == ""), model, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RestoreVersionAsync_ComparesTheHistoricalVersionWithTheCurrentDraft_AndStopsOnARefusal()
    {
        var historicalId = Guid.NewGuid();
        var historical = new FixtureFaqDTO { Answer = "older", Version = new ContentVersion { Id = historicalId, NodeId = Node, VersionNumber = 1 } };
        _store.GetVersionAsync(historicalId, Arg.Any<CancellationToken>()).Returns(historical);

        var result = await _model.RestoreVersionAsync(historicalId, 2);

        Assert.That(result.ErrorMessage, Is.EqualTo("You are not allowed to change Answer."));
        await _fields.Received(1).RefusalAsync("faqs", Node, Arg.Is<object?>(o => o as FixtureFaqDTO != null && ((FixtureFaqDTO)o).Answer == "old"), historical, Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().RestoreAsync(default, default);
    }
}
