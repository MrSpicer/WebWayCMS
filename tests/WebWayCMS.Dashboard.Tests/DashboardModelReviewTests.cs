using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Dashboard;

namespace WebWayCMS.Core.Tests;

/// <summary>The Awaiting Review widget's list: the drafts in review the user may approve.</summary>
[TestFixture]
public class DashboardModelReviewTests
{
    private IContentTypeRegistry _contentTypes = null!;
    private IContentTypeRegistrationService _registrations = null!;
    private IAdminHandlerRegistry _handlers = null!;
    private IContentOverviewService _overview = null!;
    private IContentLifecycle _lifecycle = null!;
    private readonly HashSet<Guid> _approvable = [];
    private static readonly DateTime Changed = new(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);

    [SetUp]
    public void SetUp()
    {
        _approvable.Clear();
        _contentTypes = Substitute.For<IContentTypeRegistry>();
        _contentTypes.All.Returns(new List<ContentTypeDescriptor> { new("pages", typeof(PageDTO), "Page", "Pages") });
        _registrations = Substitute.For<IContentTypeRegistrationService>();
        _registrations.GetPublishedByKeyAsync(Arg.Any<CancellationToken>()).Returns(
            new Dictionary<string, ContentTypeRegistrationDTO>(StringComparer.OrdinalIgnoreCase)
            {
                ["pages"] = new() { ContentTypeKey = "pages", DisplayName = "Page", PluralDisplayName = "Pages" },
            });
        _handlers = Substitute.For<IAdminHandlerRegistry>();
        var pages = Substitute.For<IAdminCrudHandler>();
        pages.ContentType.Returns("pages");
        pages.DisplayName.Returns("Page");
        pages.IsContentType.Returns(true);
        _handlers.All.Returns(new List<IAdminCrudHandler> { pages });
        _handlers.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _handlers.GetHandler("pages").Returns(pages);
        _overview = Substitute.For<IContentOverviewService>();
        _overview.GetCountsByTypeAsync(Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ContentTypeCounts>(StringComparer.OrdinalIgnoreCase));
        _lifecycle = Substitute.For<IContentLifecycle>();
        _lifecycle.AuthorizeAsync(Arg.Any<ContentOperation>(), Arg.Any<CancellationToken>())
            .Returns(call => _approvable.Contains(call.Arg<ContentOperation>().NodeId ?? Guid.Empty)
                ? ContentGuardDecision.Allow
                : ContentGuardDecision.Deny("no"));
    }

    private DashboardModel Model(IContentLifecycle? lifecycle)
        => new(_contentTypes, _registrations, _handlers, _overview, Substitute.For<ICMSRouteService>(),
            Substitute.For<IUserAdminService>(), lifecycle: lifecycle);

    private static RecentContentItem InReview(Guid nodeId)
        => new(nodeId, "pages", "About", "Edited", ContentVersionState.InReview, Changed, true);

    [Test]
    public async Task GetAwaitingReviewAsync_ListsOnlyWhatTheGateLetsTheUserApprove()
    {
        Guid mine = Guid.NewGuid(), theirs = Guid.NewGuid();
        _approvable.Add(theirs);
        _overview.GetInReviewAsync(ContentVariant.Default, Arg.Is<IReadOnlyCollection<string>>(k => k.SequenceEqual(new[] { "pages" })),
                DashboardModel.ReviewCandidateCount, Arg.Any<CancellationToken>())
            .Returns(new List<RecentContentItem> { InReview(mine), InReview(theirs) });

        var waiting = await Model(_lifecycle).GetAwaitingReviewAsync();

        Assert.That(waiting, Is.EqualTo(new[]
        {
            new DashboardRecentItem("About", "Page", "Edited", ContentVersionState.InReview, Changed, true, $"/wadmin/pages/edit/{theirs}"),
        }));
        await _lifecycle.Received(1).AuthorizeAsync(
            new ContentOperation(ContentLifecycleAction.Approve, "pages", mine), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetAwaitingReviewAsync_ShowsAtMostTheRecentCount()
    {
        var rows = Enumerable.Range(0, DashboardModel.RecentCount + 3).Select(_ => InReview(Guid.NewGuid())).ToList();
        _approvable.UnionWith(rows.Select(r => r.NodeId));
        _overview.GetInReviewAsync(Arg.Any<ContentVariant>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(rows);

        var waiting = await Model(_lifecycle).GetAwaitingReviewAsync();

        Assert.That(waiting, Has.Count.EqualTo(DashboardModel.RecentCount));
    }

    [Test]
    public async Task GetAwaitingReviewAsync_WithoutTheGate_IsEmpty()
    {
        var waiting = await Model(null).GetAwaitingReviewAsync();

        Assert.That(waiting, Is.Empty);
        await _overview.DidNotReceiveWithAnyArgs().GetInReviewAsync(default!, default!, default);
    }
}
