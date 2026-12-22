using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>The evaluator as callers use it: the current actor, the current site, the cached rules.</summary>
[TestFixture]
public class PermissionServiceTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();
    private string _db = null!;
    private FakeContentReadCache _cache = null!;
    private IContentActorContext _actors = null!;
    private ISiteContext _sites = null!;
    private ITenantContext _tenants = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _cache = new FakeContentReadCache();
        _actors = Substitute.For<IContentActorContext>();
        _actors.Current.Returns(Actor(new Claim(ClaimTypes.Role, "Editor")));
        _sites = Substitute.For<ISiteContext>();
        _sites.SiteId.Returns(Site);
        _tenants = Substitute.For<ITenantContext>();
        _tenants.TenantId.Returns(Tenant);
    }

    private static ContentActor Actor(params Claim[] claims)
        => new(Guid.NewGuid(), new ClaimsPrincipal(new ClaimsIdentity(claims.Append(new Claim(ClaimTypes.NameIdentifier, "u1")), "Cookies")), false);

    private async Task AddAsync(params PermissionRuleDTO[] rules)
    {
        await using var db = TestContexts.Cms(_db);
        db.Set<PermissionRuleDTO>().AddRange(rules);
        await db.SaveChangesAsync();
    }

    private static PermissionRuleDTO Rule(string permission, PermissionEffect effect, PermissionRuleScope scope = PermissionRuleScope.System, Guid? scopeId = null)
        => new() { Id = Guid.NewGuid(), RoleName = "Editor", Permission = permission, Effect = effect, Scope = scope, ScopeId = scopeId };

    private PermissionService Service(CmsDbContext? context = null)
        => new(context ?? TestContexts.Cms(_db), _cache, _actors, _sites, _tenants);

    [Test]
    public async Task CheckAsync_UsesTheCurrentActorSiteAndTenant()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Allow, PermissionRuleScope.Site, Site),
            Rule(ContentPermissions.Delete, PermissionEffect.Allow, PermissionRuleScope.Tenant, Tenant));
        var service = Service();

        Assert.Multiple(async () =>
        {
            Assert.That((await service.CheckAsync(new PermissionRequest(ContentPermissions.Edit))).Allowed, Is.True);
            Assert.That(await service.IsAllowedAsync(ContentPermissions.Delete), Is.True);
            Assert.That(await service.IsAllowedAsync(ContentPermissions.Publish), Is.False);
        });
        Assert.Multiple(() =>
        {
            Assert.That(_cache.Keys, Is.EqualTo(new[] { PermissionService.CacheKey }));
            Assert.That(_cache.FactoryCalls, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CheckAsync_ReusesTheRules_UntilTheTenantsGenerationMoves()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Allow));
        var generation = Substitute.For<ICmsCacheGeneration>();
        generation.KeyFor(Tenant).Returns("1");
        var service = new PermissionService(TestContexts.Cms(_db), _cache, _actors, _sites, _tenants, generation);

        await service.IsAllowedAsync(ContentPermissions.Edit);
        await service.CheckManyAsync([new PermissionRequest(ContentPermissions.Edit), new PermissionRequest(ContentPermissions.Delete)]);
        var reads = _cache.Tokens.Count;
        generation.KeyFor(Tenant).Returns("2");
        await service.IsAllowedAsync(ContentPermissions.Edit);

        Assert.Multiple(() =>
        {
            Assert.That(reads, Is.EqualTo(1));
            Assert.That(_cache.Tokens, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task EvaluatorAsync_ForASubject_IgnoresTheCurrentActor()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Allow));
        _actors.Current.Returns(new ContentActor(null, null, true));
        var service = Service();

        var visitor = await service.EvaluatorAsync(PermissionSubject.Anonymous);
        var admin = await service.EvaluatorAsync(PermissionSubject.Anonymous with { IsSignedIn = true, IsSystemAdmin = true });

        Assert.Multiple(() =>
        {
            Assert.That(visitor.Subject, Is.SameAs(PermissionSubject.Anonymous));
            Assert.That(visitor.Rules.Count, Is.EqualTo(1));
            Assert.That(visitor.SiteId, Is.EqualTo(Site));
            Assert.That(admin.IsUnrestricted, Is.True);
            Assert.That(() => service.EvaluatorAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task CheckAsync_WithoutAGeneration_ReadsTheRulesEachTime()
    {
        var service = Service();

        await service.IsAllowedAsync(ContentPermissions.Edit);
        await service.IsAllowedAsync(ContentPermissions.Edit);

        Assert.That(_cache.Tokens, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task CheckAsync_OutsideASite_AppliesOnlyRulesAboveTheSite()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Allow, PermissionRuleScope.Site, Site));
        _sites.SiteId.Returns(_ => throw new InvalidOperationException("no site"));

        Assert.That(await Service().IsAllowedAsync(ContentPermissions.Edit), Is.False);
    }

    [Test]
    public async Task CheckAsync_TheSystem_IsAlwaysAllowed_WithoutReadingRules()
    {
        _actors.Current.Returns(ContentActor.System);

        var decisions = await Service().CheckManyAsync([new PermissionRequest(ContentPermissions.Delete), new PermissionRequest("users.manage")]);

        Assert.Multiple(() =>
        {
            Assert.That(decisions.Select(d => d.Reason), Is.EqualTo(new[] { PermissionDecisionReason.System, PermissionDecisionReason.System }));
            Assert.That(decisions.All(d => d.Allowed));
            Assert.That(_cache.FactoryCalls, Is.Zero);
        });
    }

    [Test]
    public async Task CheckManyAsync_ASystemAdminOrNoRequests_ReadNoRules()
    {
        var admin = Service();
        _actors.Current.Returns(Actor(new Claim(PermissionSubject.SystemAdminClaim, "true")));
        var decision = (await admin.CheckManyAsync([new PermissionRequest(ContentPermissions.Delete)]))[0];
        _actors.Current.Returns(Actor());

        Assert.Multiple(async () =>
        {
            Assert.That(decision.Reason, Is.EqualTo(PermissionDecisionReason.SystemAdmin));
            Assert.That(await Service().CheckManyAsync([]), Is.Empty);
            Assert.That(_cache.FactoryCalls, Is.Zero);
        });
    }

    [Test]
    public async Task CheckManyAsync_AVisitor_GetsOnlyWhatIsPublic()
    {
        _actors.Current.Returns(ContentActor.Anonymous);

        var decisions = await Service().CheckManyAsync([
            new PermissionRequest(ContentPermissions.View) { State = ContentVersionState.Published },
            new PermissionRequest(ContentPermissions.View) { State = ContentVersionState.Draft },
        ]);

        Assert.That(decisions.Select(d => d.Allowed), Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public async Task CheckAsync_ForASubject_EvaluatesTheirRules()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Deny));
        var subject = new PermissionSubject("u7", new HashSet<string> { "Editor" }, true, false);

        var decision = await Service().CheckAsync(subject, new PermissionRequest(ContentPermissions.Edit));

        Assert.Multiple(() =>
        {
            Assert.That(decision.Allowed, Is.False);
            Assert.That(decision.Rule!.Permission, Is.EqualTo(ContentPermissions.Edit));
        });
    }

    [Test]
    public async Task CheckAsync_InATransaction_ReadsTheDatabaseNotTheCache()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Allow));

        Assert.That(await Service(TestContexts.CmsInTransaction(_db)).IsAllowedAsync(ContentPermissions.Edit), Is.True);
        Assert.That(_cache.FactoryCalls, Is.Zero);
    }

    [Test]
    public async Task EvaluatorAsync_TheSystemAndASystemAdmin_AreUnrestricted_AUserGetsTheRules()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Allow, PermissionRuleScope.Site, Site));

        _actors.Current.Returns(ContentActor.System);
        var system = await Service().EvaluatorAsync();
        _actors.Current.Returns(Actor(new Claim(PermissionSubject.SystemAdminClaim, "true")));
        var admin = await Service().EvaluatorAsync();
        _actors.Current.Returns(Actor(new Claim(ClaimTypes.Role, "Editor")));
        var user = await Service().EvaluatorAsync();

        Assert.Multiple(() =>
        {
            Assert.That(system.Subject, Is.Null);
            Assert.That(system.IsUnrestricted, Is.True);
            Assert.That(system.Decide(new PermissionRequest(ContentPermissions.Delete)).Reason, Is.EqualTo(PermissionDecisionReason.System));
            Assert.That(admin.IsUnrestricted, Is.True);
            Assert.That(admin.Decide(new PermissionRequest(ContentPermissions.Delete)).Reason, Is.EqualTo(PermissionDecisionReason.SystemAdmin));
            Assert.That(user.IsUnrestricted, Is.False);
            Assert.That(user.SiteId, Is.EqualTo(Site));
            Assert.That(user.TenantId, Is.EqualTo(Tenant));
            Assert.That(user.Decide(new PermissionRequest(ContentPermissions.Edit)).Allowed, Is.True);
            Assert.That(user.Decide(new PermissionRequest(ContentPermissions.Delete)).Allowed, Is.False);
        });
    }

    [Test]
    public void NullArguments_Throw()
    {
        var db = TestContexts.Cms(_db);
        var service = Service(db);
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionService(null!, _cache, _actors, _sites, _tenants), Throws.ArgumentNullException);
            Assert.That(() => new PermissionService(db, null!, _actors, _sites, _tenants), Throws.ArgumentNullException);
            Assert.That(() => new PermissionService(db, _cache, null!, _sites, _tenants), Throws.ArgumentNullException);
            Assert.That(() => new PermissionService(db, _cache, _actors, null!, _tenants), Throws.ArgumentNullException);
            Assert.That(new PermissionService(db, _cache, _actors, _sites), Is.Not.Null);
            Assert.That(() => service.CheckAsync(null!), Throws.ArgumentNullException);
            Assert.That(() => service.CheckAsync(null!, new PermissionRequest("x")), Throws.ArgumentNullException);
            Assert.That(() => service.CheckAsync(PermissionSubject.Anonymous, null!), Throws.ArgumentNullException);
            Assert.That(() => service.CheckManyAsync(null!), Throws.ArgumentNullException);
            Assert.That(() => service.IsAllowedAsync(" "), Throws.ArgumentException);
        });
    }

    [Test]
    public async Task CheckAsync_WithoutATenantContext_AppliesNoTenantRules()
    {
        await AddAsync(Rule(ContentPermissions.Edit, PermissionEffect.Allow, PermissionRuleScope.Tenant, Tenant),
            Rule(ContentPermissions.Delete, PermissionEffect.Allow, PermissionRuleScope.Tenant, Tenant));
        var service = new PermissionService(TestContexts.Cms(_db), _cache, _actors, _sites);
        var subject = new PermissionSubject("u1", new HashSet<string> { "Editor" }, true, false);

        Assert.Multiple(async () =>
        {
            Assert.That(await service.IsAllowedAsync(ContentPermissions.Edit), Is.False);
            Assert.That((await service.CheckAsync(subject, new PermissionRequest(ContentPermissions.Delete))).Allowed, Is.False);
        });
    }
}
