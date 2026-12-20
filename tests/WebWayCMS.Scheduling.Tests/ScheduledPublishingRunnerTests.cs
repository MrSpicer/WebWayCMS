using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Users;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Scheduling;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Users;

namespace WebWayCMS.Core.Tests.Scheduling;

[TestFixture]
public class ScheduledPublishingRunnerTests
{
    private const string Type = "articles";

    private IContentScheduleStore _store = null!;
    private IContentWriteHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private UserManager<IdentityUser> _users = null!;
    private IUserClaimsPrincipalFactory<IdentityUser> _principals = null!;
    private ServiceProvider _services = null!;
    private ContentVariantScope _variantScope = null!;
    private ScheduledPublishingRunner _runner = null!;

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentScheduleStore>();
        _registry = Substitute.For<IContentWriteHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.SupportsPublishing.Returns(true);
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _handler.UnpublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _registry.GetHandler(Type).Returns(_handler);
        _users = IdentityTestDoubles.UserManager();
        _principals = Substitute.For<IUserClaimsPrincipalFactory<IdentityUser>>();
        _variantScope = new ContentVariantScope();

        _services = new ServiceCollection()
            .AddSingleton(_store)
            .AddSingleton(_registry)
            .AddSingleton(_users)
            .AddSingleton(_principals)
            .AddSingleton<IUserPrincipalSource, IdentityUserPrincipalSource>()
            .AddSingleton<IContentVariantScope>(_variantScope)
            .BuildServiceProvider();
        _runner = new ScheduledPublishingRunner(_services.GetRequiredService<IServiceScopeFactory>());
    }

    [TearDown]
    public void TearDown()
    {
        _users.Dispose();
        _services.Dispose();
    }

    private ScheduledAction Due(ScheduledActionKind kind = ScheduledActionKind.Publish, string type = Type)
        => new(kind, Guid.NewGuid(), type, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(-1));

    private void Schedule(params ScheduledAction[] due)
        => _store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(due);

    /// <summary>A usable account <paramref name="userId"/>; returns the principal the runner should act as.</summary>
    private ClaimsPrincipal User(Guid userId, bool locked = false, bool confirmed = true)
    {
        var user = new IdentityUser { Id = userId.ToString() };
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id)], "Identity.Application"));
        _users.FindByIdAsync(user.Id).Returns(user);
        _users.IsLockedOutAsync(user).Returns(locked);
        _users.IsEmailConfirmedAsync(user).Returns(confirmed);
        _principals.CreateAsync(user).Returns(principal);
        return principal;
    }

    [Test]
    public void Ctor_NullScopes_Throws()
        => Assert.That(() => new ScheduledPublishingRunner(null!), Throws.ArgumentNullException);

    [Test]
    public async Task RunOnceAsync_NothingDue_DoesNothing()
    {
        Schedule();

        Assert.That(await _runner.RunOnceAsync(), Is.Zero);
        await _store.Received(1).FindDueAsync(Arg.Any<DateTime>(), ScheduledPublishingRunner.BatchSize, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunOnceAsync_DateSetByTheSystem_PublishesAsTheSystem()
    {
        var due = Due();
        Schedule(due);
        var asSystem = false;
        _handler.PublishAsync(due.NodeId, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            asSystem = SystemActorScope.IsActive;
            return new AdminSaveResult(true, "Page published; some zone changes failed: x");
        });

        var done = await _runner.RunOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That(done, Is.EqualTo(1));
            Assert.That(asSystem, Is.True);
            Assert.That(SystemActorScope.IsActive, Is.False);
        });
    }

    [Test]
    public async Task RunOnceAsync_OpensTheVersionsVariantScope()
    {
        var due = new ScheduledAction(ScheduledActionKind.Publish, Guid.NewGuid(), Type, Guid.NewGuid(),
            DateTime.UtcNow.AddMinutes(-1), "fr", "seg");
        Schedule(due);
        ContentVariant seen = default;
        _handler.PublishAsync(due.NodeId, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            seen = _variantScope.Current;
            return new AdminSaveResult(true);
        });

        var done = await _runner.RunOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That(done, Is.EqualTo(1));
            Assert.That(seen, Is.EqualTo(new ContentVariant("fr", "seg")));
            Assert.That(_variantScope.Current, Is.EqualTo(ContentVariant.Default));
        });
    }

    [Test]
    public async Task RunOnceAsync_DateSetByAUser_UnpublishesAsThatUser()
    {
        var due = Due(ScheduledActionKind.Unpublish);
        Schedule(due);
        var userId = Guid.NewGuid();
        var principal = User(userId);
        _store.FindSchedulerUserIdAsync(due, Arg.Any<CancellationToken>()).Returns(userId);
        ClaimsPrincipal? actingAs = null;
        _handler.UnpublishAsync(due.NodeId, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            actingAs = UserActorScope.Principal;
            return new AdminSaveResult(true);
        });

        var done = await _runner.RunOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That(done, Is.EqualTo(1));
            Assert.That(actingAs, Is.SameAs(principal));
            Assert.That(UserActorScope.Principal, Is.Null);
        });
        await _handler.DidNotReceiveWithAnyArgs().PublishAsync(default);
    }

    [TestCase(false, true, true, TestName = "RunOnceAsync_UserMissing_Skips")]
    [TestCase(true, true, true, TestName = "RunOnceAsync_UserLockedOut_Skips")]
    [TestCase(true, false, false, TestName = "RunOnceAsync_UserEmailUnconfirmed_Skips")]
    public async Task RunOnceAsync_UnusableUser_Skips(bool exists, bool locked, bool confirmed)
    {
        var due = Due();
        Schedule(due);
        var userId = Guid.NewGuid();
        if (exists)
            User(userId, locked, confirmed);
        _store.FindSchedulerUserIdAsync(due, Arg.Any<CancellationToken>()).Returns(userId);

        Assert.That(await _runner.RunOnceAsync(), Is.Zero);
        await _handler.DidNotReceiveWithAnyArgs().PublishAsync(default);
    }

    [Test]
    public async Task RunOnceAsync_NoHandler_OrOneThatDoesNotPublish_Skips()
    {
        var notPublishing = Substitute.For<IAdminCrudHandler>();
        notPublishing.SupportsPublishing.Returns(false);
        _registry.GetHandler("registrations").Returns(notPublishing);
        Schedule(Due(type: "unknown"), Due(type: "registrations"));

        Assert.That(await _runner.RunOnceAsync(), Is.Zero);
        await notPublishing.DidNotReceiveWithAnyArgs().PublishAsync(default);
    }

    [Test]
    public async Task RunOnceAsync_AFailure_StaysDue_IsRetried_AndWidensTheBatch_UntilItSucceeds()
    {
        var due = Due();
        Schedule(due);
        _handler.PublishAsync(due.NodeId, Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "Denied."), new AdminSaveResult(false), new AdminSaveResult(true));

        var first = await _runner.RunOnceAsync();
        var second = await _runner.RunOnceAsync();
        var third = await _runner.RunOnceAsync();
        var fourth = await _runner.RunOnceAsync();

        Assert.That(new[] { first, second, third, fourth }, Is.EqualTo(new[] { 0, 0, 1, 1 }));
        Received.InOrder(() =>
        {
            _store.FindDueAsync(Arg.Any<DateTime>(), ScheduledPublishingRunner.BatchSize, Arg.Any<CancellationToken>());
            _store.FindDueAsync(Arg.Any<DateTime>(), ScheduledPublishingRunner.BatchSize + 1, Arg.Any<CancellationToken>());
            _store.FindDueAsync(Arg.Any<DateTime>(), ScheduledPublishingRunner.BatchSize + 1, Arg.Any<CancellationToken>());
            _store.FindDueAsync(Arg.Any<DateTime>(), ScheduledPublishingRunner.BatchSize, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task RunOnceAsync_AThrowingItem_DoesNotStopTheRest()
    {
        var broken = Due();
        var fine = Due();
        Schedule(broken, fine);
        _handler.PublishAsync(broken.NodeId, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        Assert.That(await _runner.RunOnceAsync(), Is.EqualTo(1));
        await _handler.Received(1).PublishAsync(fine.NodeId, Arg.Any<CancellationToken>());
    }

    [Test]
    public void RunOnceAsync_Cancelled_Throws()
    {
        var due = Due();
        Schedule(due, Due());
        using var cts = new CancellationTokenSource();
        _handler.PublishAsync(due.NodeId, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cts.Cancel();
            return Task.FromException<AdminSaveResult>(new OperationCanceledException(cts.Token));
        });

        Assert.That(() => _runner.RunOnceAsync(cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void RunOnceAsync_CancelledBetweenItems_Throws()
    {
        var due = Due();
        Schedule(due, Due());
        using var cts = new CancellationTokenSource();
        _handler.PublishAsync(due.NodeId, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cts.Cancel();
            return new AdminSaveResult(true);
        });

        Assert.That(() => _runner.RunOnceAsync(cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task RunOnceAsync_HostWithoutAccounts_CannotActForAUser_AndSavesNothing()
    {
        var due = Due();
        Schedule(due);
        _store.FindSchedulerUserIdAsync(due, Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        using var services = new ServiceCollection().AddSingleton(_store).AddSingleton(_registry).BuildServiceProvider();

        var done = await new ScheduledPublishingRunner(services.GetRequiredService<IServiceScopeFactory>()).RunOnceAsync();

        Assert.That(done, Is.Zero);
        await _handler.DidNotReceiveWithAnyArgs().PublishAsync(default, default);
    }

    [Test]
    public void IdentityUserPrincipalSource_NullArgs_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new IdentityUserPrincipalSource(null!, _principals), Throws.ArgumentNullException);
            Assert.That(() => new IdentityUserPrincipalSource(_users, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task RunOnceAsync_RunsEverySiteInItsOwnScope_AFailingOneDoesNotStopTheRest()
    {
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([first, second]);
        var asked = new List<Guid?>();
        _store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns<IReadOnlyList<ScheduledAction>>(_ =>
        {
            asked.Add(new SiteScope().SiteId);
            return new SiteScope().SiteId == first ? throw new InvalidOperationException("down") : [Due()];
        });
        var runner = new ScheduledPublishingRunner(_services.GetRequiredService<IServiceScopeFactory>(), sites);

        Assert.That(async () => await runner.RunOnceAsync(), Throws.TypeOf<AggregateException>());

        Assert.That(asked, Is.EqualTo(new Guid?[] { first, second }));
        await _handler.Received(1).PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunOnceAsync_ASiteOfAnInactiveTenant_IsSkipped()
    {
        var (active, inactive) = (Guid.NewGuid(), Guid.NewGuid());
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([inactive, active]);
        sites.TenantOfSite(inactive).Returns(Guid.NewGuid());
        var asked = new List<Guid?>();
        _store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns<IReadOnlyList<ScheduledAction>>(_ =>
        {
            asked.Add(new SiteScope().SiteId);
            return [];
        });

        await new ScheduledPublishingRunner(_services.GetRequiredService<IServiceScopeFactory>(), sites).RunOnceAsync();

        Assert.That(asked, Is.EqualTo(new Guid?[] { active }));
    }

    [Test]
    public async Task RunOnceAsync_CountsEverySitesSuccesses()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([Guid.NewGuid(), Guid.NewGuid()]);
        Schedule(Due());

        Assert.That(await new ScheduledPublishingRunner(_services.GetRequiredService<IServiceScopeFactory>(), sites).RunOnceAsync(), Is.EqualTo(2));
    }
}
