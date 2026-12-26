using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Tests.Shared;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class SiteGrantServiceTests
{
    private AccountsDbContext _context = null!;
    private SiteGrantService _service = null!;
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _site = Guid.NewGuid();
    private readonly string _userId = Guid.NewGuid().ToString();

    [SetUp]
    public async Task SetUp()
    {
        _context = TestContexts.Accounts(TestContexts.NewDb());
        _context.Set<IdentityUser>().Add(new IdentityUser { Id = _userId, UserName = "u", Email = "u@x" });
        _context.Set<IdentityRole>().Add(new IdentityRole("Admin") { NormalizedName = "ADMIN" });
        await _context.SaveChangesAsync();
        _service = new SiteGrantService(_context);
    }

    [TearDown]
    public void TearDown() => _context.Dispose();

    private static ClaimsPrincipal Caller(string? id) => id == null
        ? new ClaimsPrincipal(new ClaimsIdentity())
        : new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "test"));

    private async Task Grant(SiteGrantScope scope, Guid? scopeId, string role = "Admin")
    {
        _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO { Id = Guid.NewGuid(), UserId = _userId, RoleName = role, Scope = scope, ScopeId = scopeId });
        await _context.SaveChangesAsync();
    }

    [Test]
    public async Task SystemAndSiteAdmin_Checks_UseGrantsAndLegacyRole()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(() => new SiteGrantService(null!), Throws.ArgumentNullException);
            Assert.That(await _service.IsSystemAdminAsync(null), Is.False);
            Assert.That(await _service.IsSystemAdminAsync(Caller("nobody")), Is.False);
            Assert.That(await _service.IsSystemAdminAsync(Caller(_userId)), Is.False);
            Assert.That(await _service.IsSiteAdminAsync(Caller(_userId), _site, _tenant), Is.False);
        });

        await Grant(SiteGrantScope.Site, _site);
        Assert.That(await _service.IsSiteAdminAsync(Caller(_userId), _site, _tenant), Is.True);
        Assert.That(await _service.IsSystemAdminAsync(Caller(_userId)), Is.False);

        // Legacy memberships count for backwards compatibility.
        var adminRoleId = await _context.Set<IdentityRole>().Where(r => r.Name == "Admin").Select(r => r.Id).SingleAsync();
        _context.Set<IdentityUserRole<string>>().Add(new IdentityUserRole<string> { UserId = _userId, RoleId = adminRoleId });
        await _context.SaveChangesAsync();
        Assert.That(await _service.IsSystemAdminAsync(Caller(_userId)), Is.True);
        Assert.That(await _service.IsSiteAdminAsync(Caller(_userId), Guid.NewGuid(), Guid.NewGuid()), Is.True);

        _context.Set<IdentityUserRole<string>>().RemoveRange(_context.Set<IdentityUserRole<string>>());
        await Grant(SiteGrantScope.Tenant, _tenant);
        Assert.That(await _service.IsSiteAdminAsync(Caller(_userId), _site, _tenant), Is.True);
        await Grant(SiteGrantScope.System, null);
        Assert.That(await _service.IsSystemAdminAsync(Caller(_userId)), Is.True);
    }

    [Test]
    public async Task IsTenantAdminAsync_NeedsATenantOrSystemAdminGrant()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await _service.IsTenantAdminAsync(null, _tenant), Is.False);
            Assert.That(await _service.IsTenantAdminAsync(Caller(_userId), _tenant), Is.False);
        });

        await Grant(SiteGrantScope.Site, _site);
        await Grant(SiteGrantScope.Tenant, _tenant, "Editor");
        await Grant(SiteGrantScope.Tenant, Guid.NewGuid());
        Assert.That(await _service.IsTenantAdminAsync(Caller(_userId), _tenant), Is.False);

        await Grant(SiteGrantScope.Tenant, _tenant);
        Assert.That(await _service.IsTenantAdminAsync(Caller(_userId), _tenant), Is.True);

        _context.Set<SiteGrantDTO>().RemoveRange(_context.Set<SiteGrantDTO>());
        await _context.SaveChangesAsync();
        await Grant(SiteGrantScope.System, null);
        Assert.That(await _service.IsTenantAdminAsync(Caller(_userId), Guid.NewGuid()), Is.True);
    }

    [Test]
    public async Task AdminChecks_ALimitedToken_IsNeverAnAdmin()
    {
        await Grant(SiteGrantScope.System, null);
        var limited = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, _userId), new Claim(PermissionSubject.TokenPermissionsClaim, "users.manage mcp.use")], "Bearer"));
        var all = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, _userId), new Claim(PermissionSubject.TokenPermissionsClaim, "* mcp.use")], "Bearer"));

        Assert.Multiple(async () =>
        {
            Assert.That(await _service.IsSystemAdminAsync(limited), Is.False);
            Assert.That(await _service.IsSiteAdminAsync(limited, _site, _tenant), Is.False);
            Assert.That(await _service.IsTenantAdminAsync(limited, _tenant), Is.False);
            Assert.That(await _service.IsSystemAdminAsync(all), Is.True, "a token holding * is not limited");
        });
    }

    [Test]
    public async Task ListAndVisibleSites_FilterByApplicableGrants()
    {
        await Grant(SiteGrantScope.Site, _site, "Editor");
        await Grant(SiteGrantScope.Tenant, _tenant, "User");
        await Grant(SiteGrantScope.System, null, "Admin");
        var other = Guid.NewGuid();

        var list = await _service.ListForSiteAsync(_site, _tenant);
        var visible = await _service.VisibleSiteIdsAsync(Caller(_userId), [_site, other], id => id == _site ? _tenant : Guid.NewGuid());
        var anonymous = await _service.VisibleSiteIdsAsync(Caller(null), [_site], _ => null);

        Assert.Multiple(() =>
        {
            Assert.That(list.Select(g => g.RoleName).OrderBy(n => n), Is.EqualTo(new[] { "Admin", "Editor", "User" }));
            Assert.That(visible, Is.EqualTo(new[] { _site, other }));
            Assert.That(anonymous, Is.Empty);
        });
    }

    [Test]
    public async Task SetGrants_ReplacesScope_AndRefusesUnknownUserOrRole()
    {
        Assert.Multiple(async () =>
        {
            Assert.That((await _service.SetGrantsAsync("missing", ["Admin"], SiteGrantScope.Site, _site)).ErrorMessage, Is.EqualTo("User not found."));
            Assert.That((await _service.SetGrantsAsync(_userId, ["Ghost"], SiteGrantScope.Site, _site)).ErrorMessage, Is.EqualTo("Role 'Ghost' does not exist."));
            Assert.That((await _service.SetGrantsAsync(_userId, ["Admin", " "], SiteGrantScope.Site, _site)).Success, Is.True);
            Assert.That((await _service.SetGrantsAsync(_userId, ["Admin"], SiteGrantScope.System, null)).Success, Is.True);
            Assert.That((await _service.SetGrantsAsync(_userId, [], SiteGrantScope.Site, _site)).Success, Is.True);
        });
    }

    [Test]
    public async Task SetGrants_LastActiveSystemAdmin_IsKept()
    {
        await Grant(SiteGrantScope.System, null);
        var locked = new IdentityUser { Id = "locked", EmailConfirmed = true, LockoutEnd = DateTimeOffset.UtcNow.AddDays(1) };
        var unconfirmed = new IdentityUser { Id = "unconfirmed" };
        var deleted = new IdentityUser { Id = "deleted", EmailConfirmed = true };
        _context.Set<IdentityUser>().AddRange(locked, unconfirmed, deleted);
        _context.Set<UserProfileDTO>().Add(new UserProfileDTO { UserId = "deleted", IsDeleted = true });
        foreach (var id in new[] { "locked", "unconfirmed", "deleted" })
            _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO { Id = Guid.NewGuid(), UserId = id, RoleName = "Admin", Scope = SiteGrantScope.System });
        await _context.SaveChangesAsync();

        var refused = await _service.SetGrantsAsync(_userId, [], SiteGrantScope.System, null);

        Assert.Multiple(async () =>
        {
            Assert.That(refused.ErrorMessage, Is.EqualTo(UserManagementGuards.LastAdminMessage));
            Assert.That(await _service.IsSystemAdminAsync(Caller(_userId)), Is.True);
        });
    }

    [Test]
    public async Task SetGrants_RemovingASystemAdmin_TakesTheMembershipToo()
    {
        await Grant(SiteGrantScope.System, null);
        var adminRoleId = await _context.Set<IdentityRole>().Where(r => r.Name == "Admin").Select(r => r.Id).SingleAsync();
        _context.Set<IdentityUser>().Add(new IdentityUser { Id = "other", EmailConfirmed = true });
        _context.Set<IdentityUserRole<string>>().AddRange(
            new IdentityUserRole<string> { UserId = _userId, RoleId = adminRoleId },
            new IdentityUserRole<string> { UserId = "other", RoleId = adminRoleId });
        await _context.SaveChangesAsync();

        var removed = await _service.SetGrantsAsync(_userId, [], SiteGrantScope.System, null);
        var noAdmin = await _service.SetGrantsAsync(_userId, [], SiteGrantScope.System, null);

        Assert.Multiple(async () =>
        {
            Assert.That(removed.Success && noAdmin.Success, Is.True);
            Assert.That(await _service.IsSystemAdminAsync(Caller(_userId)), Is.False);
            Assert.That(await _service.IsSystemAdminAsync(Caller("other")), Is.True);
        });
    }

    [Test]
    public async Task SetGrantsAsync_RecordsTheUsersRolesAtTheScope_WhenTheyChange()
    {
        var editor = new IdentityRole("Editor") { NormalizedName = "EDITOR" };
        _context.Set<IdentityRole>().Add(editor);
        _context.Set<IdentityUserRole<string>>().Add(new IdentityUserRole<string> { UserId = _userId, RoleId = editor.Id });
        await _context.SaveChangesAsync();
        var changes = new ListAccessChangeRecorder();
        var service = new SiteGrantService(_context, changes);

        await service.SetGrantsAsync(_userId, ["Admin"], SiteGrantScope.Site, _site);
        await service.SetGrantsAsync(_userId, ["admin"], SiteGrantScope.Site, _site);
        await service.SetGrantsAsync(_userId, ["Admin"], SiteGrantScope.Tenant, _tenant);
        await service.SetGrantsAsync(_userId, ["Admin"], SiteGrantScope.System, null);

        Assert.That(changes.Changes.Select(c => (c.Kind, c.UserId, c.Scope, c.ScopeId, string.Join(",", c.RolesBefore!), string.Join(",", c.RolesAfter!))),
            Is.EqualTo(new[]
            {
                (AccessChangeKind.UserRolesChanged, (string?)_userId, (PermissionRuleScope?)PermissionRuleScope.Site, (Guid?)_site, "", "Admin"),
                (AccessChangeKind.UserRolesChanged, _userId, PermissionRuleScope.Tenant, _tenant, "", "Admin"),
                (AccessChangeKind.UserRolesChanged, _userId, PermissionRuleScope.System, null, "Editor", "Admin,Editor"),
            }));
    }

    [Test]
    public void ASystemGrant_IsUniquePerUserAndRole_ThoughItNamesNoScope()
    {
        var index = _context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SiteGrantDTO))!.GetIndexes()
            .SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual(["UserId", "RoleName", "Scope"]));

        Assert.That(index?.IsUnique, Is.True);
        Assert.That(index!.GetFilter(), Is.EqualTo("\"ScopeId\" IS NULL"));
    }

    [Test]
    public async Task SetGrantsAsync_WhenAnotherSaveWasFaster_IsRefused_AndTheContextStaysUsable()
    {
        var name = TestContexts.NewDb();
        using var context = TestContexts.Accounts(name, new FailingSave());
        context.Set<IdentityUser>().Add(new IdentityUser { Id = _userId, UserName = "u" });
        context.Set<IdentityRole>().Add(new IdentityRole("Admin") { NormalizedName = "ADMIN" });
        await context.SaveChangesAsync();
        var changes = Substitute.For<IAccessChangeRecorder>();

        var (success, error) = await new SiteGrantService(context, changes).SetGrantsAsync(_userId, ["Admin"], SiteGrantScope.System, null);

        Assert.That(success, Is.False);
        Assert.That(error, Is.EqualTo("The user's roles were changed at the same time. Try again."));
        Assert.That(context.ChangeTracker.HasChanges(), Is.False);
        changes.DidNotReceiveWithAnyArgs().Record(default!);
    }

    /// <summary>Fails the save of a grant as the database does when the row exists already.</summary>
    private sealed class FailingSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            => eventData.Context!.ChangeTracker.Entries<SiteGrantDTO>().Any()
                ? throw new DbUpdateException("duplicate key")
                : ValueTask.FromResult(result);
    }
}
