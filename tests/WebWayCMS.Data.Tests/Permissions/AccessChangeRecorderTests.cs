using System.Security.Claims;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>The recorder tells the access change handlers one event per scope, with who made the changes and where.</summary>
[TestFixture]
public class AccessChangeRecorderTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Token = Guid.NewGuid();

    private List<AccessChangeEvent> _told = null!;
    private ServiceProvider _provider = null!;
    private IContentActorContext _actors = null!;
    private ISiteContext _site = null!;
    private ITenantContext _tenant = null!;

    private sealed class Handler(List<AccessChangeEvent> told) : IAccessChangeHandler
    {
        public Task HandleAsync(AccessChangeEvent accessEvent, CancellationToken ct = default)
        {
            told.Add(accessEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingHandler : IAccessChangeHandler
    {
        public Task HandleAsync(AccessChangeEvent accessEvent, CancellationToken ct = default) => throw new InvalidOperationException("boom");
    }

    [SetUp]
    public void SetUp()
    {
        _told = [];
        var services = new ServiceCollection();
        services.AddScoped<IAccessChangeHandler, FailingHandler>();
        services.AddScoped<IAccessChangeHandler>(_ => new Handler(_told));
        _provider = services.BuildServiceProvider();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(PermissionSubject.TokenIdClaim, Token.ToString())], "test"));
        _actors = Substitute.For<IContentActorContext>();
        _actors.Current.Returns(new ContentActor(Guid.NewGuid(), principal, false));
        _site = Substitute.For<ISiteContext>();
        _site.SiteId.Returns(Site);
        _tenant = Substitute.For<ITenantContext>();
        _tenant.TenantId.Returns(Tenant);
    }

    [TearDown]
    public void TearDown() => _provider.Dispose();

    private AccessChangeRecorder Recorder(TimeProvider? clock = null)
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), _actors, _site, _tenant, clock);

    private static PermissionRuleDTO Rule(Guid id, PermissionEffect effect = PermissionEffect.Allow)
        => new() { Id = id, RoleName = "Writers", Permission = ContentPermissions.Edit, Effect = effect };

    [Test]
    public void Constructor_NullScopes_Throws_AndRecordNeedsAChange()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new AccessChangeRecorder(null!), Throws.ArgumentNullException);
            Assert.That(() => Recorder().Record(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task DisposeAsync_TellsEveryHandlerOnce_WhoWhereAndWhat_EvenAfterOneFails()
    {
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));
        var recorder = Recorder(clock);
        recorder.Record(AccessChange.RoleCreated("Writers"));
        recorder.Record(AccessChange.RoleRenamed("Writers", "Authors"));

        await recorder.DisposeAsync();
        await recorder.DisposeAsync();

        Assert.That(_told, Has.Count.EqualTo(1));
        Assert.That(_told[0] with { Changes = [] }, Is.EqualTo(new AccessChangeEvent([], "u1", Token, Site, Tenant, new DateTime(2026, 12, 22, 10, 0, 0))));
        Assert.That(_told[0].Changes.Select(c => c.Kind), Is.EqualTo(new[] { AccessChangeKind.RoleCreated, AccessChangeKind.RoleRenamed }));
    }

    [Test]
    public void Dispose_NothingRecorded_TellsNobody_AndSomethingRecorded_TellsThem()
    {
        Recorder().Dispose();
        Assert.That(_told, Is.Empty);

        var recorder = Recorder();
        recorder.Record(AccessChange.RoleDeleted("Writers"));
        recorder.Dispose();
        Assert.That(_told.Single().Changes.Single().RoleName, Is.EqualTo("Writers"));
    }

    [Test]
    public async Task ARuleRemovedAndAddedAgain_IsOneChange()
    {
        Guid same = Guid.NewGuid(), other = Guid.NewGuid();
        var recorder = Recorder();
        recorder.Record(AccessChange.RuleRemoved(Rule(same)));
        recorder.Record(AccessChange.RuleAdded(Rule(other)));
        recorder.Record(AccessChange.RuleAdded(Rule(same, PermissionEffect.Deny)));

        await recorder.DisposeAsync();

        var changes = _told.Single().Changes;
        Assert.Multiple(() =>
        {
            Assert.That(changes.Select(c => c.Kind), Is.EqualTo(new[] { AccessChangeKind.RuleChanged, AccessChangeKind.RuleAdded }));
            Assert.That((changes[0].RuleBefore!.Effect, changes[0].RuleAfter!.Effect), Is.EqualTo((PermissionEffect.Allow, PermissionEffect.Deny)));
        });
    }

    [Test]
    public async Task TheSystem_NoUser_NoToken_NoSite_AreNull()
    {
        _site.SiteId.Returns(_ => throw new InvalidOperationException("no site"));
        _actors.Current.Returns(ContentActor.System);
        var system = Recorder();
        system.Record(AccessChange.RoleCreated("A"));
        await system.DisposeAsync();

        _actors.Current.Returns(new ContentActor(null, new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u2")], "test")), false));
        var user = Recorder();
        user.Record(AccessChange.RoleCreated("B"));
        await user.DisposeAsync();

        var bare = new AccessChangeRecorder(_provider.GetRequiredService<IServiceScopeFactory>());
        bare.Record(AccessChange.RoleCreated("C"));
        await bare.DisposeAsync();

        Assert.Multiple(() =>
        {
            Assert.That((_told[0].ActorUserId, _told[0].ActorTokenId, _told[0].SiteId), Is.EqualTo(((string?)null, (Guid?)null, (Guid?)null)));
            Assert.That((_told[1].ActorUserId, _told[1].ActorTokenId), Is.EqualTo(("u2", (Guid?)null)));
            Assert.That((_told[2].ActorUserId, _told[2].SiteId, _told[2].TenantId), Is.EqualTo(((string?)null, (Guid?)null, (Guid?)null)));
        });
    }

    [Test]
    public void AFailureToReachTheHandlers_IsLogged_NeverThrown()
    {
        var scopes = Substitute.For<IServiceScopeFactory>();
        scopes.CreateScope().Returns(_ => throw new InvalidOperationException("disposed"));
        var recorder = new AccessChangeRecorder(scopes);
        recorder.Record(AccessChange.RoleCreated("A"));

        Assert.That(async () => await recorder.DisposeAsync(), Throws.Nothing);
    }

    [Test]
    public void AccessChange_Factories_SetTheirKind_AndSortTheirLists()
    {
        var rule = Rule(Guid.NewGuid());
        var roles = AccessChange.UserRoles("u", PermissionRuleScope.Site, Site, ["b", "A", "a"], ["C"]);
        var created = AccessChange.TokenCreated(Token, "u", ["z", "a"]);
        var revoked = AccessChange.TokenRevoked(Token, "u", ["a"]);

        Assert.Multiple(() =>
        {
            Assert.That((roles.Kind, roles.UserId, roles.Scope, roles.ScopeId), Is.EqualTo((AccessChangeKind.UserRolesChanged, "u", (PermissionRuleScope?)PermissionRuleScope.Site, (Guid?)Site)));
            Assert.That(roles.RolesBefore, Is.EqualTo(new[] { "A", "b" }));
            Assert.That(roles.RolesAfter, Is.EqualTo(new[] { "C" }));
            Assert.That((created.Kind, created.TokenId, created.TokenPermissions), Is.EqualTo((AccessChangeKind.TokenCreated, (Guid?)Token, created.TokenPermissions)));
            Assert.That(created.TokenPermissions, Is.EqualTo(new[] { "a", "z" }));
            Assert.That(revoked.Kind, Is.EqualTo(AccessChangeKind.TokenRevoked));
            Assert.That(AccessChange.RuleAdded(rule).RuleAfter, Is.EqualTo(rule).And.Not.SameAs(rule));
            Assert.That(AccessChange.RuleRemoved(rule).Kind, Is.EqualTo(AccessChangeKind.RuleRemoved));
            Assert.That(AccessChange.SameRoles(["a", "B"], ["b", "A", "a"]), Is.True);
            Assert.That(AccessChange.SameRoles(["a"], ["a", "c"]), Is.False);
        });
    }
}
