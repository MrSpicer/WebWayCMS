using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Tenancy;

using WebWayCMS.Tests.Shared;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>Where the rule service keeps role and item rules, and how a role's rules follow a rename or delete.</summary>
[TestFixture]
public class PermissionRuleServiceTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Node = Guid.NewGuid();

    private string _mainDb = null!;
    private string _tenantDb = null!;
    private bool _tenantDown;
    private CancellationTokenSource? _cancelWhenDown;
    private ServiceProvider _provider = null!;
    private CatalogDbContext _catalog = null!;
    private CmsDbContext _content = null!;
    private ITenantMirror _mirror = null!;

    [SetUp]
    public async Task SetUp()
    {
        var catalogDb = TestContexts.NewDb();
        (_mainDb, _tenantDb, _tenantDown) = (TestContexts.NewDb(), TestContexts.NewDb(), false);
        var services = new ServiceCollection();
        services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(catalogDb));
        services.AddScoped(_ => TenantOverrideScope.TenantId != Tenant ? TestContexts.Cms(_mainDb)
            : _tenantDown ? Down() : TestContexts.Cms(_tenantDb));
        _provider = services.BuildServiceProvider();
        _catalog = _provider.CreateScope().ServiceProvider.GetRequiredService<CatalogDbContext>();
        _content = TestContexts.Cms(_mainDb);
        _mirror = Substitute.For<ITenantMirror>();
        _catalog.Tenants.AddRange(
            new TenantDTO { Id = TenantDefaults.DefaultTenantId, Name = "Default", State = TenantState.Active },
            new TenantDTO { Id = Tenant, Name = "B", ConnectionString = "Host=b", State = TenantState.Active });
        await _catalog.SaveChangesAsync();
    }

    private CmsDbContext Down()
    {
        _cancelWhenDown?.Cancel();
        throw new InvalidOperationException("down");
    }

    [TearDown]
    public void TearDown()
    {
        _content.Dispose();
        _catalog.Dispose();
        _provider.Dispose();
    }

    private PermissionRuleService Service(TimeProvider? clock = null)
        => new(_catalog, _content, _mirror, _provider.GetRequiredService<IServiceScopeFactory>(), clock);

    private static PermissionRuleDTO RoleRule(string role = "Writers", string permission = ContentPermissions.Edit) => new()
    {
        RoleName = role, Permission = permission,
    };

    private static PermissionRuleDTO ItemRule(string role = "Writers") => new()
    {
        RoleName = role, Permission = ContentPermissions.View, TargetKind = PermissionTargetKind.Item, NodeId = Node,
        Effect = PermissionEffect.Deny,
    };

    private static async Task<List<PermissionRuleDTO>> RowsAsync(string db)
    {
        await using var context = TestContexts.Cms(db);
        return await context.Set<PermissionRuleDTO>().ToListAsync();
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var scopes = _provider.GetRequiredService<IServiceScopeFactory>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionRuleService(null!, _content, _mirror, scopes), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleService(_catalog, null!, _mirror, scopes), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleService(_catalog, _content, null!, scopes), Throws.ArgumentNullException);
            Assert.That(() => new PermissionRuleService(_catalog, _content, _mirror, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task AddAsync_RoleRule_IsKeptInTheCatalogAndCopiedToTheOtherTenants()
    {
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));

        var added = await Service(clock).AddAsync(RoleRule(" Writers "));

        var rules = await Service().ListRoleRulesAsync();
        Assert.Multiple(() =>
        {
            Assert.That(added, Is.EqualTo((true, (string?)null)));
            Assert.That(rules.Single().RoleName, Is.EqualTo("Writers"));
            Assert.That(rules.Single().Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(rules.Single().CreatedUtc, Is.EqualTo(new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc)));
        });
        await _mirror.Received(1).TryMirrorAsync(Tenant, Arg.Any<CancellationToken>());
        await _mirror.DidNotReceive().TryMirrorAsync(TenantDefaults.DefaultTenantId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AddAsync_KeepsAGivenId()
    {
        var id = Guid.NewGuid();
        await Service().AddAsync(RoleRule() with { Id = id });
        Assert.That((await Service().ListRoleRulesAsync()).Single().Id, Is.EqualTo(id));
    }

    [Test]
    public async Task AddAsync_ItemRule_IsKeptInTheCurrentTenantsDatabase()
    {
        var added = await Service().AddAsync(ItemRule());

        Assert.Multiple(async () =>
        {
            Assert.That(added.Success, Is.True);
            Assert.That((await Service().ListItemRulesAsync(Node)).Single().Effect, Is.EqualTo(PermissionEffect.Deny));
            Assert.That(await Service().ListRoleRulesAsync(), Is.Empty);
        });
        await _mirror.DidNotReceiveWithAnyArgs().TryMirrorAsync(default);
    }

    [Test]
    public async Task ListItemRulesOfRoleAsync_ListsTheRolesRulesOnKnownItems()
    {
        _content.Add(new ContentNode { Id = Node, ContentTypeKey = "pages" });
        await _content.SaveChangesAsync();
        await Service().AddAsync(ItemRule());
        await Service().AddAsync(ItemRule("Others"));
        await Service().AddAsync(ItemRule() with { NodeId = Guid.NewGuid() });
        await Service().AddAsync(RoleRule());

        var rules = await Service().ListItemRulesOfRoleAsync(" Writers ");

        Assert.Multiple(() =>
        {
            Assert.That(rules.Select(r => (r.RoleName, r.NodeId)), Is.EqualTo(new[] { ("Writers", (Guid?)Node) }));
            Assert.That(() => Service().ListItemRulesOfRoleAsync(" "), Throws.ArgumentException);
        });
    }

    [Test]
    public async Task AddAsync_InvalidRule_IsRefused()
    {
        var added = await Service().AddAsync(RoleRule(""));
        Assert.That(added, Is.EqualTo((false, (string?)"A rule needs a role name of at most 256 characters.")));
        Assert.That(() => Service().AddAsync(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task RemoveAsync_RemovesARoleRuleOrAnItemRule()
    {
        await Service().AddAsync(RoleRule());
        await Service().AddAsync(ItemRule());
        var role = (await Service().ListRoleRulesAsync()).Single();
        var item = (await Service().ListItemRulesAsync(Node)).Single();
        _mirror.ClearReceivedCalls();

        Assert.Multiple(async () =>
        {
            Assert.That((await Service().RemoveAsync(role.Id)).Success, Is.True);
            Assert.That((await Service().RemoveAsync(item.Id)).Success, Is.True);
            Assert.That(await Service().RemoveAsync(item.Id), Is.EqualTo((false, (string?)PermissionRuleService.NotFoundMessage)));
            Assert.That(await RowsAsync(_mainDb), Is.Empty);
        });
        await _mirror.Received(1).TryMirrorAsync(Tenant, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RenameRoleAsync_MovesRoleAndItemRulesInEveryDatabase()
    {
        await Service().AddAsync(RoleRule());
        await Service().AddAsync(RoleRule("Others"));
        await Service().AddAsync(ItemRule());
        await using (var tenant = TestContexts.Cms(_tenantDb))
        {
            tenant.Set<PermissionRuleDTO>().Add(ItemRule() with { Id = Guid.NewGuid() });
            await tenant.SaveChangesAsync();
        }

        var renamed = await Service().RenameRoleAsync("Writers", " Authors ");

        Assert.Multiple(async () =>
        {
            Assert.That(renamed, Is.EqualTo((true, (string?)null)));
            Assert.That((await Service().ListRoleRulesAsync()).Select(r => r.RoleName), Is.EquivalentTo(new[] { "Authors", "Others" }));
            Assert.That((await RowsAsync(_mainDb)).Where(r => r.NodeId != null).Select(r => r.RoleName), Is.EqualTo(new[] { "Authors" }));
            Assert.That((await RowsAsync(_tenantDb)).Select(r => r.RoleName), Is.EqualTo(new[] { "Authors" }));
        });
    }

    [Test]
    public async Task EveryCommittedChange_IsRecorded_WithTheRuleBeforeAndAfter()
    {
        var changes = new ListAccessChangeRecorder();
        var service = new PermissionRuleService(_catalog, _content, _mirror, _provider.GetRequiredService<IServiceScopeFactory>(), changes: changes);
        await service.AddAsync(RoleRule());
        await service.AddAsync(ItemRule());
        await using (var tenant = TestContexts.Cms(_tenantDb))
        {
            tenant.Set<PermissionRuleDTO>().Add(ItemRule() with { Id = Guid.NewGuid() });
            await tenant.SaveChangesAsync();
        }
        var role = (await service.ListRoleRulesAsync()).Single();
        var item = (await service.ListItemRulesAsync(Node)).Single();
        await service.AddAsync(RoleRule("Others"));
        var other = (await service.ListRoleRulesAsync()).Single(r => r.RoleName == "Others");
        await service.RemoveAsync(other.Id);
        await service.RemoveAsync(Guid.NewGuid());
        changes.Changes.Clear();

        await service.RenameRoleAsync("Writers", "Authors");
        var renamed = changes.Changes.ToList();
        changes.Changes.Clear();
        await service.DeleteRoleAsync("Authors");

        Assert.Multiple(() =>
        {
            Assert.That(renamed.Select(c => c.Kind), Is.All.EqualTo(AccessChangeKind.RuleChanged));
            Assert.That(renamed.Select(c => (c.RuleBefore!.RoleName, c.RuleAfter!.RoleName)).ToList(), Has.Count.EqualTo(3).And.All.EqualTo(("Writers", "Authors")));
            Assert.That(renamed.Select(c => c.RuleBefore!.Id), Does.Contain(role.Id).And.Contain(item.Id));
            Assert.That(changes.Changes.Select(c => (c.Kind, c.RuleBefore!.RoleName)).ToList(),
                Has.Count.EqualTo(3).And.All.EqualTo((AccessChangeKind.RuleRemoved, "Authors")));
        });
    }

    [Test]
    public async Task AddAndRemove_AreRecorded()
    {
        var changes = new ListAccessChangeRecorder();
        var service = new PermissionRuleService(_catalog, _content, _mirror, _provider.GetRequiredService<IServiceScopeFactory>(), changes: changes);
        await service.AddAsync(RoleRule());
        await service.AddAsync(ItemRule());
        var role = (await service.ListRoleRulesAsync()).Single();
        var item = (await service.ListItemRulesAsync(Node)).Single();
        await service.RemoveAsync(role.Id);
        await service.RemoveAsync(item.Id);
        await service.RemoveAsync(Guid.NewGuid());

        Assert.That(changes.Changes.Select(c => (c.Kind, (c.RuleAfter ?? c.RuleBefore)!.Id)), Is.EqualTo(new[]
        {
            (AccessChangeKind.RuleAdded, role.Id), (AccessChangeKind.RuleAdded, item.Id),
            (AccessChangeKind.RuleRemoved, role.Id), (AccessChangeKind.RuleRemoved, item.Id),
        }));
    }

    [Test]
    public async Task DeleteRoleAsync_RemovesItsRulesEverywhere()
    {
        await Service().AddAsync(RoleRule());
        await Service().AddAsync(RoleRule("Others"));
        await Service().AddAsync(ItemRule());

        var deleted = await Service().DeleteRoleAsync("Writers");

        Assert.Multiple(async () =>
        {
            Assert.That(deleted.Success, Is.True);
            Assert.That((await Service().ListRoleRulesAsync()).Select(r => r.RoleName), Is.EqualTo(new[] { "Others" }));
            Assert.That((await RowsAsync(_mainDb)).Where(r => r.NodeId != null), Is.Empty);
        });
        Assert.That(() => Service().DeleteRoleAsync(" "), Throws.ArgumentException);
    }

    [Test]
    public async Task RenameRoleAsync_ATenantDatabaseThatFails_IsNamed()
    {
        await Service().AddAsync(RoleRule());
        _tenantDown = true;

        var renamed = await Service().RenameRoleAsync("Writers", "Authors");

        Assert.Multiple(async () =>
        {
            Assert.That(renamed, Is.EqualTo((false, (string?)"The item rules of this role could not be changed in the database of: B.")));
            Assert.That((await Service().ListRoleRulesAsync()).Single().RoleName, Is.EqualTo("Authors"));
        });
    }

    [Test]
    public async Task RenameRoleAsync_BadNewNames_AreRefused()
    {
        Assert.Multiple(async () =>
        {
            Assert.That((await Service().RenameRoleAsync("Writers", " ")).ErrorMessage, Is.EqualTo("A role needs a name of at most 256 characters."));
            Assert.That((await Service().RenameRoleAsync("Writers", new string('x', 257))).Success, Is.False);
            Assert.That((await Service().RenameRoleAsync("Writers", " everyone ")).ErrorMessage,
                Is.EqualTo("'everyone' is reserved for rules that apply to more than one role."));
            Assert.That(() => Service().RenameRoleAsync("", "X"), Throws.ArgumentException);
        });
    }

    [Test]
    public void RenameRoleAsync_CancelledWhileATenantFails_Throws()
    {
        _tenantDown = true;
        using var cts = new CancellationTokenSource();
        _cancelWhenDown = cts;
        // Cancelled while a tenant fails: the failure is not reported as one tenant's, it ends the call.
        Assert.That(() => Service().RenameRoleAsync("Writers", "Authors", cts.Token), Throws.InvalidOperationException);
    }
}
