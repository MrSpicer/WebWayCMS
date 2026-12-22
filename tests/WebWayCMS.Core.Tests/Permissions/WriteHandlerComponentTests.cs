using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>
/// A save names the item's component (a page's page type) to the gate, and keeps the stored values of the component's
/// settings the actor may not view.
/// </summary>
[TestFixture]
public class WriteHandlerComponentTests
{
    private static readonly Guid Node = Guid.NewGuid();
    private IContentStore<FixtureFaqDTO> _store = null!;
    private IContentFieldAccess _access = null!;
    private FixtureFaqModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        var mapper = new MapperConfiguration(c => c.AddProfile(new FixtureFaqProfile())).CreateMapper();
        _store = Substitute.For<IContentStore<FixtureFaqDTO>>();
        _store.GetCurrentDraftAsync(Node, Arg.Any<CancellationToken>())
            .Returns(new FixtureFaqDTO { Answer = "old", Version = new ContentVersion { NodeId = Node, VersionNumber = 2, Title = "Q" } });
        _store.SaveDraftAsync(Arg.Any<FixtureFaqDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: Node));
        _access = Substitute.For<IContentFieldAccess>();
        _model = new FixtureFaqModel(_store, mapper,
            new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), fieldAccess: _access));
    }

    [Test]
    public async Task SaveUpsertAsync_AnEdit_KeepsTheHiddenSettingsOfTheCurrentDraft()
    {
        var model = new FixtureFaqUpsertViewModel { NodeId = Node, Title = "Q", Answer = "new", FaqTopicId = Guid.NewGuid(), ExpectedVersionNumber = 2 };

        var result = await _model.SaveUpsertAsync(model);

        Assert.That(result.Success, Is.True);
        await _access.Received(1).KeepHiddenSettingsAsync("faqs", Node,
            Arg.Is<object>(o => o is FixtureFaqUpsertViewModel && ((FixtureFaqUpsertViewModel)o).Answer == "old"), model, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SaveUpsertAsync_ACreate_KeepsNothing()
    {
        var result = await _model.SaveUpsertAsync(new FixtureFaqUpsertViewModel { Title = "Q", Answer = "a", FaqTopicId = Guid.NewGuid() });

        Assert.That(result.Success, Is.True);
        await _access.DidNotReceiveWithAnyArgs().KeepHiddenSettingsAsync(default!, default, default!, default!, default);
    }

    [Test]
    public async Task SaveUpsertAsync_AnEditOfAMissingItem_KeepsNothing()
    {
        var gone = Guid.NewGuid();

        await _model.SaveUpsertAsync(new FixtureFaqUpsertViewModel { NodeId = gone, Title = "Q", Answer = "a", FaqTopicId = Guid.NewGuid() });

        await _access.DidNotReceiveWithAnyArgs().KeepHiddenSettingsAsync(default!, default, default!, default!, default);
    }

    [Test]
    public async Task PageSave_NamesItsPageType_ToTheGate()
    {
        var lifecycle = new CapturingContentLifecycle { DenyReason = "No." };
        var services = new ContentWriteServices(Substitute.For<IChangeSetScope>(), TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(), lifecycle);
        var page = new PageModel(Substitute.For<IContentStore<PageDTO>>(), TestSupport.CreateMapper(), Substitute.For<IPageControllerRegistry>(),
            Substitute.For<IRouteRegistrationService>(), Substitute.For<ICMSRouteService>(), Substitute.For<IContentZoneService>(),
            Substitute.For<IPageSetRecorder>(), Substitute.For<IContentStore<RouteDTO>>(), Substitute.For<ICmsTransaction>(),
            Substitute.For<ICMSRouteRegistry>(), services);

        await page.SaveUpsertAsync(new PageUpsertViewModel { ControllerName = "Landing" });
        await page.SaveUpsertAsync(new object());

        Assert.That(lifecycle.Runs.Select(r => r.ComponentKey), Is.EqualTo(new[] { "Landing", null }));
    }
}
