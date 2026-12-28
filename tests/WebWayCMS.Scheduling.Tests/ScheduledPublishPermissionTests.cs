using System.Security.Claims;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Scheduling;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Users;

namespace WebWayCMS.Core.Tests.Scheduling;

/// <summary>
/// A scheduled publish is decided by the real permission guard when it runs, for the user who set the date: it waits (stays
/// due) while the draft is not approved or the user may no longer publish, and runs once that changes.
/// </summary>
[TestFixture]
public class ScheduledPublishPermissionTests
{
    private const string Type = "articles";
    private static readonly Guid UserId = Guid.NewGuid();

    private ScheduledAction _due = null!;
    private ContentVersionState _state;
    private bool _mayPublish;
    private List<string?> _refusals = null!;
    private int _published;
    private ServiceProvider _services = null!;
    private ScheduledPublishingRunner _runner = null!;

    [SetUp]
    public void SetUp()
    {
        _state = ContentVersionState.Approved;
        _mayPublish = true;
        _refusals = [];
        _published = 0;
        _due = new ScheduledAction(ScheduledActionKind.Publish, Guid.NewGuid(), Type, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(-1));

        var store = Substitute.For<IContentScheduleStore>();
        store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ => _published == 0 ? [_due] : Array.Empty<ScheduledAction>());
        store.FindSchedulerUserIdAsync(_due, Arg.Any<CancellationToken>()).Returns(UserId);

        var principals = Substitute.For<IUserPrincipalSource>();
        principals.FindAsync(UserId, Arg.Any<CancellationToken>()).Returns(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId.ToString())], "Identity.Application")));

        var guard = Guard();
        var handler = Substitute.For<IContentWriteHandler>();
        handler.SupportsPublishing.Returns(true);
        handler.PublishAsync(_due.NodeId, Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var decision = await guard.CheckAsync(new ContentLifecycleRequest(
                ContentLifecycleAction.Publish, Type, _due.NodeId, null, new ContentActor(UserId, UserActorScope.Principal, false), ContentVariant.Default));
            if (!decision.Allowed)
            {
                _refusals.Add(decision.Reason);
                return new AdminSaveResult(false, decision.Reason);
            }
            _published++;
            return new AdminSaveResult(true);
        });
        var registry = Substitute.For<IContentWriteHandlerRegistry>();
        registry.GetHandler(Type).Returns(handler);

        _services = new ServiceCollection().AddSingleton(store).AddSingleton(registry).AddSingleton(principals).BuildServiceProvider();
        _runner = new ScheduledPublishingRunner(_services.GetRequiredService<IServiceScopeFactory>());
    }

    [TearDown]
    public void TearDown() => _services.Dispose();

    /// <summary>The CMS's own guard: <see cref="Type"/> needs approval, and the user holds Publish while <see cref="_mayPublish"/>.</summary>
    private PermissionLifecycleGuard Guard()
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(c => new PermissionDecision(
                _mayPublish && c.Arg<PermissionSubject>().UserId == UserId.ToString() && c.Arg<PermissionRequest>().Permission == ContentPermissions.Publish,
                PermissionDecisionReason.Rule));
        var ancestry = Substitute.For<IContentAncestry>();
        ancestry.DescribeAsync(_due.NodeId, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(_ => new ContentItemFacts(null, _state, []));
        var review = Substitute.For<IContentReviewPolicy>();
        review.RequiresApproval(Type).Returns(true);
        return new PermissionLifecycleGuard(permissions, ancestry, review: review);
    }

    [TestCase(ContentVersionState.Draft)]
    [TestCase(ContentVersionState.InReview)]
    public async Task RunOnceAsync_ADraftNotApproved_StaysDue_AndPublishesOnceApproved(ContentVersionState state)
    {
        _state = state;
        var before = await _runner.RunOnceAsync();
        _state = ContentVersionState.Approved;
        var after = await _runner.RunOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That((before, after, _published), Is.EqualTo((0, 1, 1)));
            Assert.That(_refusals, Is.EqualTo(new[] { PermissionLifecycleGuard.ApprovalRequiredMessage }));
        });
    }

    [Test]
    public async Task RunOnceAsync_AUserWhoMayNoLongerPublish_IsRefused_UntilTheyMayAgain()
    {
        _mayPublish = false;
        var refused = await _runner.RunOnceAsync();
        _mayPublish = true;
        var allowed = await _runner.RunOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That((refused, allowed, _published), Is.EqualTo((0, 1, 1)));
            Assert.That(_refusals, Is.EqualTo(new[] { ContentLifecycle.DeniedMessage(ContentLifecycleAction.Publish) }));
        });
    }
}
