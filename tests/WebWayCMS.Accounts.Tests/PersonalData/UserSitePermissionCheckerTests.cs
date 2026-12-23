using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class UserSitePermissionCheckerTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid OtherSite = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();

    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private AccountsDbContext _context = null!;
    private IPermissionService _permissions = null!;
    private ServiceProvider _scopes = null!;

    [SetUp]
    public void SetUp()
    {
        _provider = PersonalDataTestHost.Create();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        _permissions = Substitute.For<IPermissionService>();
        var services = new ServiceCollection();
        services.AddScoped(_ => _permissions);
        _scopes = services.BuildServiceProvider();
    }

    [TearDown]
    public void TearDown()
    {
        _scopes.Dispose();
        _scope.Dispose();
        _provider.Dispose();
    }

    private UserSitePermissionChecker Checker(ISiteRegistry? sites = null, IContentActorContext? actors = null)
        => new(_context, _scopes.GetRequiredService<IServiceScopeFactory>(), sites, actors);

    private async Task<string> UserWithGrantAsync(SiteGrantScope scope, Guid? scopeId, string role = "Editor")
    {
        var user = new IdentityUser { UserName = Guid.NewGuid().ToString(), NormalizedUserName = Guid.NewGuid().ToString() };
        _context.Users.Add(user);
        _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO
        {
            Id = Guid.NewGuid(), UserId = user.Id, RoleName = role, Scope = scope, ScopeId = scopeId,
        });
        await _context.SaveChangesAsync();
        return user.Id;
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var scopes = _scopes.GetRequiredService<IServiceScopeFactory>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new UserSitePermissionChecker(null!, scopes), Throws.ArgumentNullException);
            Assert.That(() => new UserSitePermissionChecker(_context, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task AllowsAsync_InvalidArguments_Throw()
    {
        var checker = Checker();
        Assert.Multiple(() =>
        {
            Assert.That(async () => await checker.AllowsAsync("", "users.export", [Site]), Throws.ArgumentException);
            Assert.That(async () => await checker.AllowsAsync("u", " ", [Site]), Throws.ArgumentException);
            Assert.That(async () => await checker.AllowsAsync("u", "users.export", null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task AllowsAsync_NoSites_IsTrue()
    {
        Assert.That(await Checker().AllowsAsync("anyone", "users.export", []), Is.True);
    }

    [Test]
    public async Task AllowsAsync_SystemAdmin_NeedsNoRules()
    {
        var actorId = await UserWithGrantAsync(SiteGrantScope.System, null, UserProfileRules.AdminRole);

        Assert.That(await Checker().AllowsAsync(actorId, "users.export", [Site, OtherSite]), Is.True);
        await _permissions.DidNotReceiveWithAnyArgs().CheckAsync(default!, default!, default);
    }

    [Test]
    public async Task AllowsAsync_ReadsEachSitesRules_WithTheActorsRolesForIt()
    {
        var actorId = await UserWithGrantAsync(SiteGrantScope.Tenant, Tenant, "Editor");
        _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO
        {
            Id = Guid.NewGuid(), UserId = actorId, RoleName = "Admin", Scope = SiteGrantScope.Site, ScopeId = OtherSite,
        });
        await _context.SaveChangesAsync();
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantOfSite(Site).Returns(Tenant);
        sites.TenantOfSite(OtherSite).Returns(Guid.NewGuid());
        var seen = new List<(PermissionSubject Subject, PermissionRequest Request)>();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                seen.Add((call.ArgAt<PermissionSubject>(0), call.ArgAt<PermissionRequest>(1)));
                return new PermissionDecision(true, PermissionDecisionReason.Rule);
            });

        var allowed = await Checker(sites).AllowsAsync(actorId, "users.export", [Site, OtherSite]);

        Assert.Multiple(() =>
        {
            Assert.That(allowed, Is.True);
            Assert.That(seen, Has.Count.EqualTo(2));
            Assert.That(seen[0].Subject.Roles, Does.Contain("Editor"));
            Assert.That(seen[1].Subject.Roles, Does.Contain("Admin"));
            Assert.That(seen.All(s => s.Request.Permission == "users.export"), Is.True);
        });
    }

    [Test]
    public async Task AllowsAsync_WithoutTenantRegistry_UsesTheDefaultTenant()
    {
        var actorId = await UserWithGrantAsync(SiteGrantScope.Tenant, WebWayCMS.Data.Services.Tenancy.TenantDefaults.DefaultTenantId);
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));

        Assert.That(await Checker().AllowsAsync(actorId, "users.export", [Site]), Is.True);
    }

    [Test]
    public async Task AllowsAsync_DeniedOrUnavailableRules_IsFalse()
    {
        var actorId = await UserWithGrantAsync(SiteGrantScope.Site, Site);
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));
        Assert.That(await Checker().AllowsAsync(actorId, "users.export", [Site]), Is.False);

        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<PermissionDecision>(new InvalidOperationException("db down")));
        Assert.That(await Checker().AllowsAsync(actorId, "users.export", [Site]), Is.False);
    }

    [Test]
    public async Task AllowsAsync_CancelledRuleFailure_Propagates()
    {
        var actorId = await UserWithGrantAsync(SiteGrantScope.Site, Site);
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<PermissionDecision>(new OperationCanceledException()));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.That(async () => await Checker().AllowsAsync(actorId, "users.export", [Site], cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task AllowsAsync_MissingPermissionService_IsFalse()
    {
        var actorId = await UserWithGrantAsync(SiteGrantScope.Site, Site);
        using var empty = new ServiceCollection().BuildServiceProvider();
        var checker = new UserSitePermissionChecker(_context, empty.GetRequiredService<IServiceScopeFactory>());

        Assert.That(await checker.AllowsAsync(actorId, "users.export", [Site]), Is.False);
    }

    [Test]
    public async Task AllowsAsync_TokenLimit_RefusesOutsideTheList_AndAppliesInside()
    {
        var actorId = await UserWithGrantAsync(SiteGrantScope.Site, Site, UserProfileRules.AdminRole);
        var noLimit = Substitute.For<IContentActorContext>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, actorId), new Claim(PermissionSubject.TokenPermissionsClaim, "users.manage")], "test"));
        noLimit.Current.Returns(new ContentActor(Guid.NewGuid(), principal, false));
        Assert.That(await Checker(null, noLimit).AllowsAsync(actorId, "users.export", [Site]), Is.False);

        var withLimit = Substitute.For<IContentActorContext>();
        var allowedPrincipal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, actorId), new Claim(PermissionSubject.TokenPermissionsClaim, "users.export")], "test"));
        withLimit.Current.Returns(new ContentActor(Guid.NewGuid(), allowedPrincipal, false));
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
        Assert.That(await Checker(null, withLimit).AllowsAsync(actorId, "users.export", [Site]), Is.True);

        var anonymous = Substitute.For<IContentActorContext>();
        anonymous.Current.Returns(ContentActor.Anonymous);
        Assert.That(await Checker(null, anonymous).AllowsAsync(actorId, "users.export", [Site]), Is.True);
    }
}
