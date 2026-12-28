using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class PersonalDataServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid DefaultTenant = TenantDefaults.DefaultTenantId;
    private static readonly Guid OtherTenant = Guid.NewGuid();
    private static readonly Guid SiteA = Guid.NewGuid();
    private static readonly Guid SiteB = Guid.NewGuid();
    private static readonly Guid SiteC = Guid.NewGuid();

    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private AccountsDbContext _context = null!;
    private UserManager<IdentityUser> _users = null!;
    private IUserCredentialSource _credentials = null!;
    private IUserSitePermissionChecker _sitePermissions = null!;
    private ISiteRegistry _sites = null!;
    private ISiteContext _siteContext = null!;

    [SetUp]
    public void SetUp()
    {
        _provider = PersonalDataTestHost.Create();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        _credentials = Substitute.For<IUserCredentialSource>();
        _credentials.RevokeAllAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(1);
        _sitePermissions = Substitute.For<IUserSitePermissionChecker>();
        _sitePermissions.AllowsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _sites = Substitute.For<ISiteRegistry>();
        _sites.TenantIds.Returns([DefaultTenant, OtherTenant]);
        _sites.SiteIds.Returns([SiteA, SiteB]);
        _sites.SiteIdsOfTenant(OtherTenant).Returns([SiteB]);
        _siteContext = Substitute.For<ISiteContext>();
        _siteContext.SiteId.Returns(SiteA);
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private ServiceProvider Scopes(params IPersonalDataContributor[] contributors)
        => ScopesWith(null, contributors);

    private ServiceProvider ScopesWith(IPersonalDataScheduleSource? schedules, params IPersonalDataContributor[] contributors)
    {
        var services = new ServiceCollection();
        services.AddDbContext<CmsDbContext>(o => o
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        foreach (var contributor in contributors)
            services.AddSingleton(contributor);
        if (schedules != null)
            services.AddSingleton(schedules);
        return services.BuildServiceProvider();
    }

    private PersonalDataService Service(ServiceProvider scopes, CatalogDbContext? catalog = null, ISiteContext? siteContext = null, ISiteRegistry? sites = null, IUserCredentialSource? credentials = null)
        => new(
            scopes.GetRequiredService<IServiceScopeFactory>(),
            _context,
            _users,
            credentials == null ? [_credentials] : [credentials],
            _sitePermissions,
            sites ?? _sites,
            catalog,
            siteContext ?? _siteContext,
            new FixedTimeProvider(Now));

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var scopes = Scopes().GetRequiredService<IServiceScopeFactory>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new PersonalDataService(null!, _context, _users, [], _sitePermissions), Throws.ArgumentNullException);
            Assert.That(() => new PersonalDataService(scopes, null!, _users, [], _sitePermissions), Throws.ArgumentNullException);
            Assert.That(() => new PersonalDataService(scopes, _context, null!, [], _sitePermissions), Throws.ArgumentNullException);
            Assert.That(() => new PersonalDataService(scopes, _context, _users, null!, _sitePermissions), Throws.ArgumentNullException);
            Assert.That(() => new PersonalDataService(scopes, _context, _users, [], null!), Throws.ArgumentNullException);
        });
    }

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeContributor(string section, PersonalDataStore store, Func<string, object?>? export = null, Func<string, Task>? erase = null,
        Func<IReadOnlyCollection<Guid?>>? sites = null)
        : IPersonalDataContributor
    {
        public Task<IReadOnlyCollection<Guid?>> SitesAsync(string userId, CancellationToken ct = default)
            => Task.FromResult(sites?.Invoke() ?? []);

        public List<string> Erased { get; } = [];
        public List<Guid?> ErasedTenants { get; } = [];

        public string SectionName => section;
        public PersonalDataStore Store => store;

        public Task<object?> ExportAsync(string userId, CancellationToken ct = default) => Task.FromResult(export?.Invoke(userId));

        public Task EraseAsync(string userId, CancellationToken ct = default)
        {
            Erased.Add(userId);
            ErasedTenants.Add(TenantOverrideScope.TenantId);
            return erase?.Invoke(userId) ?? Task.CompletedTask;
        }
    }

    private sealed class FakeScheduleSource(Func<string, Task<IReadOnlyList<PersonalDataScheduledPublish>>> list)
        : IPersonalDataScheduleSource
    {
        public Task<IReadOnlyList<PersonalDataScheduledPublish>> ListScheduledPublishesAsync(string userId, CancellationToken ct = default)
            => list(userId);
    }

    [Test]
    public async Task Defaults_NullSiteContextAndTime_AreAllowed()
    {
        using var scopes = Scopes();
        var service = new PersonalDataService(scopes.GetRequiredService<IServiceScopeFactory>(), _context, _users, [], _sitePermissions);

        Assert.That(await service.CanExportAsync("actor", "missing"), Is.False);
    }

    [Test]
    public async Task Export_UnknownUser_IsNull_AndBlankIdThrows()
    {
        var service = Service(Scopes());
        Assert.That(await service.ExportAsync("missing"), Is.Null);
        Assert.That(async () => await service.ExportAsync(" "), Throws.ArgumentException);
    }

    [Test]
    public async Task Export_ReadsCatalogAndEveryTenant_AndReportsATenantThatFails()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");
        var catalogData = new FakeContributor("Accounts", PersonalDataStore.Catalog, _ => new { Value = 1 });
        var catalogNull = new FakeContributor("Empty", PersonalDataStore.Catalog, _ => null);
        var tenant = new FakeContributor("Content", PersonalDataStore.Tenant, _ =>
            TenantOverrideScope.TenantId == OtherTenant ? throw new InvalidOperationException("down") : new { Value = 2 });
        using var scopes = Scopes(catalogData, catalogNull, tenant);
        var service = Service(scopes);

        var export = await service.ExportAsync(user.Id);

        Assert.Multiple(() =>
        {
            Assert.That(export, Is.Not.Null);
            Assert.That(export!.UserId, Is.EqualTo(user.Id));
            Assert.That(export.ExportedUtc, Is.EqualTo(Now.UtcDateTime));
            Assert.That(export.Catalog.Keys, Is.EquivalentTo(new[] { "Accounts" }));
            Assert.That(export.Tenants, Has.Count.EqualTo(2));
            Assert.That(export.Tenants[0].TenantId, Is.EqualTo(DefaultTenant));
            Assert.That(export.Tenants[0].Sections.Keys, Is.EquivalentTo(new[] { "Content" }));
            Assert.That(export.Tenants[1].TenantId, Is.EqualTo(OtherTenant));
            Assert.That(export.Tenants[1].Error, Is.Not.Null);
            Assert.That(export.Tenants[1].Sections, Is.Empty);
        });
    }

    [Test]
    public async Task Export_UsesCatalogTenants_AndFallsBackToDefaultWhenEmpty()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");
        var catalog = _provider.GetRequiredService<CatalogDbContext>();
        catalog.Tenants.Add(new TenantDTO { Id = DefaultTenant, Name = "Default", IsDefault = true, State = TenantState.Active });
        catalog.Tenants.Add(new TenantDTO { Id = OtherTenant, Name = "Other", State = TenantState.Disabled });
        await catalog.SaveChangesAsync();
        var tenant = new FakeContributor("Content", PersonalDataStore.Tenant, _ => new { Value = 1 });
        using var scopes = Scopes(tenant);
        var sitesWithoutTenants = Substitute.For<ISiteRegistry>();
        sitesWithoutTenants.TenantIds.Returns([]);
        Assert.That((await Service(scopes, catalog: catalog, sites: sitesWithoutTenants).ExportAsync(user.Id))!.Tenants, Has.Count.EqualTo(2));

        var emptyCatalog = PersonalDataTestHost.Create().GetRequiredService<CatalogDbContext>();
        Assert.That((await Service(scopes, catalog: emptyCatalog, sites: sitesWithoutTenants).ExportAsync(user.Id))!.Tenants.Single().TenantId,
            Is.EqualTo(DefaultTenant));
    }

    [Test]
    public async Task Erase_LocksTheAccount_ErasesTenantsThenCatalog_AndDeletesTheUser()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");
        var other = await PersonalDataTestHost.CreateUserAsync(_users, UniqueEmail());
        _context.Set<UserProfileDTO>().AddRange(
            new UserProfileDTO { UserId = user.Id, DisplayName = "Target" },
            new UserProfileDTO { UserId = other.Id, InvitedBy = user.Id, DeletedBy = user.Id, DisplayName = "Other" });
        await _context.SaveChangesAsync();
        var originalStamp = user.SecurityStamp;
        var locked = false;
        string? stamp = null;
        using var scopes = Scopes(
            new FakeContributor("Accounts", PersonalDataStore.Catalog, erase: _ => Task.CompletedTask),
            new FakeContributor("Content", PersonalDataStore.Tenant, erase: _ =>
            {
                var row = _context.Users.AsNoTracking().First(u => u.Id == user.Id);
                locked = row.LockoutEnd == UserAdminService.IndefiniteLockoutEnd;
                stamp = row.SecurityStamp;
                return Task.CompletedTask;
            }));
        var service = Service(scopes);

        var result = await service.EraseAsync(user.Id);

        _context.ChangeTracker.Clear();
        var profile = await _context.Set<UserProfileDTO>().AsNoTracking().FirstAsync(p => p.UserId == other.Id);
        var pending = await _context.Set<PendingErasureDTO>().AnyAsync(p => p.UserId == user.Id);
        var exists = await _context.Set<IdentityUser>().AnyAsync(u => u.Id == user.Id);
        await _credentials.Received(1).RevokeAllAsync(user.Id, Arg.Any<CancellationToken>());
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(locked, Is.True);
            Assert.That(stamp, Is.Not.Null.And.Not.EqualTo(originalStamp));
            Assert.That(pending, Is.False);
            Assert.That(exists, Is.False);
            Assert.That(profile.InvitedBy, Is.Null);
            Assert.That(profile.DeletedBy, Is.Null);
            Assert.That(profile.DisplayName, Is.EqualTo("Other"));
        });
    }

    [Test]
    public async Task Erase_UnknownUser_StillRunsContributorsAndFinishes()
    {
        var targetId = "missing-user";
        var tenant = new FakeContributor("Content", PersonalDataStore.Tenant);
        using var scopes = Scopes(tenant);
        var service = Service(scopes);

        var result = await service.EraseAsync(targetId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(tenant.Erased, Has.All.EqualTo(targetId));
            Assert.That(tenant.Erased, Has.Count.EqualTo(2));
            Assert.That(_credentials.ReceivedCalls(), Is.Empty);
        });
    }

    [Test]
    public async Task Erase_UnreachableTenant_StaysPending_AndRetryFinishesIt()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");
        var catalog = new FakeContributor("Accounts", PersonalDataStore.Catalog);
        var failOther = true;
        var tenant = new FakeContributor("Content", PersonalDataStore.Tenant, erase: _ =>
            failOther && TenantOverrideScope.TenantId == OtherTenant
                ? Task.FromException(new InvalidOperationException("down"))
                : Task.CompletedTask);
        using var scopes = Scopes(catalog, tenant);
        var service = Service(scopes);

        var first = await service.EraseAsync(user.Id);

        _context.ChangeTracker.Clear();
        var pendingAfterFirst = await _context.Set<PendingErasureDTO>().AnyAsync(p => p.UserId == user.Id);
        var userAfterFirst = await _context.Set<IdentityUser>().AnyAsync(u => u.Id == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(first.Pending, Is.True);
            Assert.That(first.Success, Is.False);
            Assert.That(first.PendingTenants, Is.EqualTo(new[] { OtherTenant }));
            Assert.That(pendingAfterFirst, Is.True);
            Assert.That(userAfterFirst, Is.True);
            Assert.That(catalog.Erased, Is.Empty);
        });

        failOther = false;
        var done = await service.RetryPendingAsync();
        _context.ChangeTracker.Clear();
        var pendingAfterRetry = await _context.Set<PendingErasureDTO>().AnyAsync(p => p.UserId == user.Id);
        var userAfterRetry = await _context.Set<IdentityUser>().AnyAsync(u => u.Id == user.Id);

        Assert.Multiple(() =>
        {
            Assert.That(done, Is.EqualTo(1));
            Assert.That(pendingAfterRetry, Is.False);
            Assert.That(userAfterRetry, Is.False);
            Assert.That(catalog.Erased, Is.EqualTo(new[] { user.Id }));
        });
    }

    [Test]
    public async Task Erase_CatalogFailure_LeavesPending_AndRemovesTheRowWhenItVanished()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");
        var fail = new FakeContributor("Accounts", PersonalDataStore.Catalog, erase: _ =>
            Task.FromException(new InvalidOperationException("catalog down")));
        using var scopes = Scopes(fail);
        var result = await Service(scopes).EraseAsync(user.Id);

        _context.ChangeTracker.Clear();
        var stillPending = await _context.Set<PendingErasureDTO>().AnyAsync(p => p.UserId == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Pending, Is.False);
            Assert.That(result.ErrorMessage, Is.Not.Null);
            Assert.That(stillPending, Is.True);
        });

        var user2 = await PersonalDataTestHost.CreateUserAsync(_users, UniqueEmail());
        var removesAndFails = new FakeContributor("Accounts", PersonalDataStore.Catalog, erase: _ =>
        {
            var row = _context.Set<PendingErasureDTO>().FirstOrDefault(p => p.UserId == user2.Id);
            if (row != null)
            {
                _context.Set<PendingErasureDTO>().Remove(row);
                _context.SaveChanges();
            }
            return Task.FromException(new InvalidOperationException("also down"));
        });
        using var scopes2 = Scopes(removesAndFails);
        var second = await Service(scopes2).EraseAsync(user2.Id);

        Assert.That(second.Success, Is.False);
    }

    [Test]
    public async Task RetryPending_WhenAnEraseThrows_IsLoggedAndReturnsZero()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");
        _context.Set<PendingErasureDTO>().Add(new PendingErasureDTO { UserId = user.Id, RequestedUtc = Now.UtcDateTime });
        await _context.SaveChangesAsync();
        var throwing = Substitute.For<IUserCredentialSource>();
        throwing.RevokeAllAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<int>(new InvalidOperationException("down")));
        using var scopes = Scopes();

        var done = await Service(scopes, credentials: throwing).RetryPendingAsync();

        Assert.That(done, Is.Zero);
    }

    [Test]
    public async Task RetryPending_WithNone_ReturnsZero()
    {
        using var scopes = Scopes();
        Assert.That(await Service(scopes).RetryPendingAsync(), Is.Zero);
    }

    [Test]
    public async Task ListScheduledPublishes_CombinesTenants_AndSkipsOneThatFails()
    {
        var schedule = new PersonalDataScheduledPublish(Guid.NewGuid(), "pages", "Title", "", "", "Publish", Now.UtcDateTime, SiteA, Guid.Empty);
        var source = new FakeScheduleSource(userId => TenantOverrideScope.TenantId == OtherTenant
            ? Task.FromException<IReadOnlyList<PersonalDataScheduledPublish>>(new InvalidOperationException("down"))
            : Task.FromResult<IReadOnlyList<PersonalDataScheduledPublish>>([schedule]));
        using var scopes = ScopesWith(source);
        var service = Service(scopes);

        var list = await service.ListScheduledPublishesAsync("user");
        var blank = await service.ListScheduledPublishesAsync(" ");

        Assert.Multiple(() =>
        {
            Assert.That(list, Has.Count.EqualTo(1));
            Assert.That(list[0].TenantId, Is.EqualTo(DefaultTenant));
            Assert.That(blank, Is.Empty);
        });
    }

    [Test]
    public async Task CanExportAndPurge_CheckTheNamedPermissionOnEverySpannedSite()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");
        _context.Set<SiteGrantDTO>().AddRange(
            new SiteGrantDTO { Id = Guid.NewGuid(), UserId = user.Id, RoleName = "User", Scope = SiteGrantScope.System },
            new SiteGrantDTO { Id = Guid.NewGuid(), UserId = user.Id, RoleName = "User", Scope = SiteGrantScope.Tenant, ScopeId = OtherTenant },
            new SiteGrantDTO { Id = Guid.NewGuid(), UserId = user.Id, RoleName = "User", Scope = SiteGrantScope.Site, ScopeId = SiteC });
        await _context.SaveChangesAsync();
        IReadOnlyCollection<Guid>? seen = null;
        string? permission = null;
        _sitePermissions.AllowsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                permission = call.ArgAt<string>(1);
                seen = call.ArgAt<IReadOnlyCollection<Guid>>(2);
                return true;
            });
        using var scopes = Scopes();
        var service = Service(scopes);

        Assert.That(await service.CanExportAsync("actor", user.Id), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(permission, Is.EqualTo(WebWayCMS.Accounts.AccountsPermissions.ExportUserData));
            Assert.That(seen, Is.EquivalentTo(new[] { SiteA, SiteB, SiteC }));
        });
        Assert.That(await service.CanPurgeAsync("actor", user.Id), Is.True);
        Assert.That(permission, Is.EqualTo(WebWayCMS.Accounts.AccountsPermissions.PurgeUserData));
    }

    [Test]
    public async Task CanExport_NoSpannedSites_IsFalse_AndInvalidArgumentsThrow()
    {
        var siteContext = Substitute.For<ISiteContext>();
        siteContext.SiteId.Returns(_ => throw new InvalidOperationException("no site"));
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([]);
        using var scopes = Scopes();
        var service = Service(scopes, sites: sites, siteContext: siteContext);
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "person@example.com");

        Assert.That(await service.CanExportAsync("actor", user.Id), Is.False);
        Assert.That(async () => await service.CanExportAsync("", user.Id), Throws.ArgumentException);
        Assert.That(async () => await service.CanPurgeAsync("actor", " "), Throws.ArgumentException);
        await _sitePermissions.DidNotReceiveWithAnyArgs().AllowsAsync(default!, default!, default!, default);
    }

    private async Task<IReadOnlyCollection<Guid>?> SitesCheckedAsync(FakeContributor contributor)
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, UniqueEmail());
        IReadOnlyCollection<Guid>? seen = null;
        _sitePermissions.AllowsAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Do<IReadOnlyCollection<Guid>>(s => seen = s), Arg.Any<CancellationToken>())
            .Returns(false);
        using var scopes = Scopes(contributor);

        Assert.That(await Service(scopes).CanExportAsync("actor", user.Id), Is.False);
        Assert.That(await Service(scopes).CanPurgeAsync("actor", user.Id), Is.False);
        return seen;
    }

    [Test]
    public async Task CanExport_ChecksTheSitesTheUsersContentIsOn()
    {
        // No grant reaches B or C any more, but the user's work is there.
        var seen = await SitesCheckedAsync(new FakeContributor("Content", PersonalDataStore.Tenant,
            sites: () => TenantOverrideScope.TenantId == OtherTenant ? [SiteB, SiteC] : []));

        Assert.That(seen, Is.EquivalentTo(new[] { SiteA, SiteB, SiteC }));
    }

    [Test]
    public async Task CanExport_ContentOfTheWholeTenant_ChecksEachOfItsSites()
    {
        _sites.SiteIdsOfTenant(OtherTenant).Returns([SiteB, SiteC]);

        var seen = await SitesCheckedAsync(new FakeContributor("Content", PersonalDataStore.Tenant,
            sites: () => TenantOverrideScope.TenantId == OtherTenant ? [null] : []));

        Assert.That(seen, Is.EquivalentTo(new[] { SiteA, SiteB, SiteC }));
    }

    [Test]
    public async Task CanExport_ATenantThatCannotBeRead_CountsWithAllItsSites()
    {
        var seen = await SitesCheckedAsync(new FakeContributor("Content", PersonalDataStore.Tenant,
            sites: () => TenantOverrideScope.TenantId == OtherTenant ? throw new InvalidOperationException("down") : []));

        Assert.That(seen, Is.EquivalentTo(new[] { SiteA, SiteB }));
    }
}
