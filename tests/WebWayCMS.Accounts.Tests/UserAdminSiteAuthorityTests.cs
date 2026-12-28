using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Data.Tests;

/// <summary>What user management may do on one site: a site Admin never reaches beyond it, a system Admin does.</summary>
[TestFixture]
public class UserAdminSiteAuthorityTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid OtherSite = Guid.NewGuid();
    private static readonly UserProfileInput NoProfile = new(null, null, null);

    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private AccountsDbContext _context = null!;
    private UserManager<IdentityUser> _users = null!;
    private UserAdminService _service = null!;
    private string _systemAdmin = null!;
    private string _siteAdmin = null!;

    [SetUp]
    public async Task SetUp()
    {
        var db = TestContexts.NewDb();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton<ICmsModelExtension, PasskeyModelMarker>();
        services.AddDbContext<AccountsDbContext>(o => o
            .UseInMemoryDatabase(db)
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddIdentityCore<IdentityUser>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AccountsDbContext>()
            .AddDefaultTokenProviders();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in UserProfileRules.BuiltInRoles)
            await roles.CreateAsync(new IdentityRole(role));

        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(TenantDefaults.DefaultTenantId);
        var site = Substitute.For<ISiteContext>();
        site.SiteId.Returns(Site);
        _service = new UserAdminService(_context, _users, roles, [], tenant, site,
            personalData: Substitute.For<IPersonalDataService>()); // allows no purge

        _systemAdmin = await UserAsync("system@example.com", ("Admin", SiteGrantScope.System, null));
        _siteAdmin = await UserAsync("site@example.com", ("Admin", SiteGrantScope.Site, Site));
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private async Task<string> UserAsync(string email, params (string Role, SiteGrantScope Scope, Guid? ScopeId)[] grants)
    {
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        Assert.That((await _users.CreateAsync(user)).Succeeded, Is.True);
        foreach (var (role, scope, scopeId) in grants)
            _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO { Id = Guid.NewGuid(), UserId = user.Id, RoleName = role, Scope = scope, ScopeId = scopeId });
        await _context.SaveChangesAsync();
        return user.Id;
    }

    private async Task<List<(string, SiteGrantScope, Guid?)>> GrantsAsync(string userId)
        => (await _context.Set<SiteGrantDTO>().AsNoTracking().Where(g => g.UserId == userId).ToListAsync())
            .Select(g => (g.RoleName, g.Scope, g.ScopeId)).ToList();

    private async Task<IList<string>> MembershipsAsync(string userId)
        => await _users.GetRolesAsync((await _users.FindByIdAsync(userId))!);

    [Test]
    public async Task Invite_AdminOfASite_IsNoSystemAdmin()
    {
        var invited = await _service.InviteAsync(new UserInvite("new@example.com", NoProfile, ["Admin", "Editor"]), _siteAdmin);

        var memberships = await MembershipsAsync(invited.UserId!);
        Assert.Multiple(async () =>
        {
            Assert.That(memberships, Is.EqualTo(new[] { "Editor" }));
            Assert.That(await GrantsAsync(invited.UserId!), Is.EquivalentTo(new (string, SiteGrantScope, Guid?)[]
            {
                ("Admin", SiteGrantScope.Site, Site), ("Editor", SiteGrantScope.Site, Site)
            }));
        });
    }

    [Test]
    public async Task SetRoles_GrantingAdmin_StoresNoAdminMembership()
    {
        var user = await UserAsync("u@example.com", ("User", SiteGrantScope.Site, Site));

        Assert.That((await _service.SetRolesAsync(user, ["Admin"], _siteAdmin)).Success, Is.True);

        Assert.That(await MembershipsAsync(user), Is.Empty);
        Assert.That(await GrantsAsync(user), Is.EqualTo(new (string, SiteGrantScope, Guid?)[] { ("Admin", SiteGrantScope.Site, Site) }));
    }

    [Test]
    public async Task SetRoles_None_RemovesTheSitesGrantsOnly()
    {
        var user = await UserAsync("u@example.com", ("Editor", SiteGrantScope.Site, Site), ("Editor", SiteGrantScope.Site, OtherSite));

        Assert.That((await _service.SetRolesAsync(user, [], _siteAdmin)).Success, Is.True);

        Assert.That(await GrantsAsync(user), Is.EqualTo(new (string, SiteGrantScope, Guid?)[] { ("Editor", SiteGrantScope.Site, OtherSite) }));
    }

    [Test]
    public async Task SetRoles_WiderRole_OnlyASystemAdminRemovesIt()
    {
        var user = await UserAsync("u@example.com", ("Editor", SiteGrantScope.Tenant, TenantDefaults.DefaultTenantId));

        var refused = await _service.SetRolesAsync(user, [], _siteAdmin);
        var kept = await _service.SetRolesAsync(user, ["Editor", "User"], _siteAdmin);
        var afterKept = await GrantsAsync(user);
        var removed = await _service.SetRolesAsync(user, ["User"], _systemAdmin);

        Assert.Multiple(async () =>
        {
            Assert.That(refused.ErrorMessage, Is.EqualTo(UserAdminService.RolesOutsideSiteMessage));
            Assert.That(kept.Success, Is.True);
            Assert.That(afterKept, Is.EquivalentTo(new (string, SiteGrantScope, Guid?)[]
            {
                ("Editor", SiteGrantScope.Tenant, TenantDefaults.DefaultTenantId), ("User", SiteGrantScope.Site, Site)
            }), "a role held through a wider grant is not granted again");
            Assert.That(removed.Success, Is.True);
            Assert.That(await GrantsAsync(user), Is.EqualTo(new (string, SiteGrantScope, Guid?)[] { ("User", SiteGrantScope.Site, Site) }));
        });
    }

    [Test]
    public async Task SetRoles_DemotingASystemAdmin_RemovesGrantAndMembership()
    {
        var granted = await UserAsync("g@example.com", ("Admin", SiteGrantScope.System, null));
        var member = await UserAsync("m@example.com");
        await _users.AddToRoleAsync((await _users.FindByIdAsync(member))!, "Admin");

        var bySite = await _service.SetRolesAsync(granted, [], _siteAdmin);
        var memberBySite = await _service.SetRolesAsync(member, [], _siteAdmin);
        var bySystem = await _service.SetRolesAsync(granted, ["Editor"], _systemAdmin);
        var memberBySystem = await _service.SetRolesAsync(member, [], _systemAdmin);

        Assert.Multiple(async () =>
        {
            Assert.That(bySite.ErrorMessage, Is.EqualTo(UserAdminService.RolesOutsideSiteMessage));
            Assert.That(memberBySite.ErrorMessage, Is.EqualTo(UserAdminService.RolesOutsideSiteMessage));
            Assert.That(bySystem.Success && memberBySystem.Success, Is.True);
            Assert.That(await GrantsAsync(granted), Is.EqualTo(new (string, SiteGrantScope, Guid?)[] { ("Editor", SiteGrantScope.Site, Site) }));
            Assert.That(await MembershipsAsync(member), Is.Empty);
        });
    }

    [Test]
    public async Task SetRoles_LastSystemAdmin_Refused_ButASiteMayLoseItsAdmin()
    {
        var other = await UserAsync("o@example.com", ("Admin", SiteGrantScope.Site, Site));

        var last = await _service.SetRolesAsync(_systemAdmin, [], _siteAdmin);
        var site = await _service.SetRolesAsync(_siteAdmin, [], other);

        Assert.Multiple(() =>
        {
            Assert.That(last.ErrorMessage, Is.EqualTo(UserManagementGuards.LastAdminMessage));
            Assert.That(site.Success, Is.True);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task AccountWrites_OnAUserWithAccessElsewhere_AreRefusedToASiteAdmin(bool systemAdminTarget)
    {
        var target = systemAdminTarget
            ? await UserAsync("t@example.com", ("Admin", SiteGrantScope.System, null))
            : await UserAsync("t@example.com", ("User", SiteGrantScope.Site, Site), ("Admin", SiteGrantScope.Site, OtherSite));
        var writes = new Dictionary<string, Func<string, Task<UserAdminResult>>>
        {
            ["email"] = a => _service.UpdateAsync(target, new UserUpdate("taken@example.com", null, NoProfile), a),
            ["confirm"] = a => _service.ConfirmEmailAsync(target, a),
            ["lock"] = a => _service.LockAsync(target, a),
            ["unlock"] = a => _service.UnlockAsync(target, a),
            ["sign out"] = a => _service.SignOutEverywhereAsync(target, a),
            ["2fa"] = a => _service.ResetTwoFactorAsync(target, a),
            ["tokens"] = a => _service.RevokeApiTokensAsync(target, a),
            ["passkeys"] = a => _service.RemovePasskeysAsync(target, a),
            ["login"] = a => _service.RemoveExternalLoginAsync(target, "Google", "k", a),
            ["delete"] = a => _service.SoftDeleteAsync(target, a),
        };

        Assert.Multiple(async () =>
        {
            foreach (var (name, write) in writes)
                Assert.That((await write(_siteAdmin)).ErrorMessage, Is.EqualTo(UserAdminService.OutsideSiteMessage), name);
            Assert.That((await _users.FindByIdAsync(target))!.Email, Is.EqualTo("t@example.com"));
        });

        Assert.That((await _service.SoftDeleteAsync(target, _systemAdmin)).Success, Is.True);
        Assert.Multiple(async () =>
        {
            Assert.That((await _service.RestoreAsync(target, _siteAdmin)).ErrorMessage, Is.EqualTo(UserAdminService.OutsideSiteMessage));
            Assert.That((await _service.PurgeAsync(target, _siteAdmin)).ErrorMessage, Is.EqualTo(UserAdminService.PurgeOutsideSiteMessage));
            Assert.That((await _service.RestoreAsync(target, _systemAdmin)).Success, Is.True);
        });
    }

    [Test]
    public async Task AccountWrites_OnTheSitesOwnUserAndOnOneself_AreAllowed()
    {
        var user = await UserAsync("u@example.com", ("User", SiteGrantScope.Site, Site));
        _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO { Id = Guid.NewGuid(), UserId = _siteAdmin, RoleName = "User", Scope = SiteGrantScope.Site, ScopeId = OtherSite });
        await _context.SaveChangesAsync();

        Assert.Multiple(async () =>
        {
            Assert.That((await _service.UpdateAsync(user, new UserUpdate("moved@example.com", null, NoProfile), _siteAdmin)).Success, Is.True);
            Assert.That((await _service.UpdateAsync(_siteAdmin, new UserUpdate("site@example.com", null, new UserProfileInput("Me", null, null)), _siteAdmin)).Success, Is.True);
        });
    }

    [Test]
    public async Task Roles_RenameMovesGrants_AndAGrantedRoleCannotBeDeleted()
    {
        await _service.CreateRoleAsync("Writers", _systemAdmin);
        var user = await UserAsync("u@example.com", ("Writers", SiteGrantScope.Site, OtherSite), ("Writers", SiteGrantScope.Site, Site));

        Assert.That((await _service.RenameRoleAsync("Writers", "Authors", _systemAdmin)).Success, Is.True);

        Assert.Multiple(async () =>
        {
            Assert.That((await GrantsAsync(user)).Select(g => g.Item1), Is.EqualTo(new[] { "Authors", "Authors" }));
            Assert.That((await _service.ListRolesAsync()).Single(r => r.Name == "Authors").MemberCount, Is.EqualTo(1));
            Assert.That((await _service.DeleteRoleAsync("Authors", _systemAdmin)).ErrorMessage, Does.Contain("1 member(s)"));
        });
    }

    [Test]
    public async Task RoleCountsAndFilter_AreThoseOfThisSite()
    {
        // The membership is what other sites' grants leave behind; here the user is only an Editor.
        var user = await UserAsync("u@example.com", ("Admin", SiteGrantScope.Site, OtherSite), ("Editor", SiteGrantScope.Site, Site));
        var account = (await _users.FindByIdAsync(user))!;
        await _users.AddToRolesAsync(account, ["Admin", "Editor"]);
        // An account from before the grants has only its membership.
        var legacy = await UserAsync("legacy@example.com");
        await _users.AddToRoleAsync((await _users.FindByIdAsync(legacy))!, "Editor");

        var roles = await _service.ListRolesAsync();
        var admins = await _service.ListAsync(new UserListQuery { Role = "Admin" });
        var editors = await _service.ListAsync(new UserListQuery { Role = "Editor" });

        Assert.Multiple(() =>
        {
            Assert.That(roles.Single(r => r.Name == "Admin").MemberCount, Is.EqualTo(2));
            Assert.That(roles.Single(r => r.Name == "Editor").MemberCount, Is.EqualTo(2));
            Assert.That(admins.Items.Select(u => u.UserId), Is.EquivalentTo(new[] { _systemAdmin, _siteAdmin }));
            Assert.That(editors.Items.Select(u => u.UserId), Is.EquivalentTo(new[] { user, legacy }));
            Assert.That(editors.Items.Single(u => u.UserId == user).Roles, Is.EqualTo(new[] { "Editor" }));
        });
    }
}
