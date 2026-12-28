using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Users;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Tests;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Scheduling;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Users;

namespace WebWayCMS.Core.Tests.Scheduling;

[TestFixture]
public class TenantSchedulingTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    private string _db = null!;

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private Guid AddDue(ContentNode? node = null)
    {
        using var ctx = TestContexts.Cms(_db);
        node ??= new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles" };
        ctx.Add(node);
        ctx.Add(new ContentVersion
        {
            Id = Guid.NewGuid(),
            NodeId = node.Id,
            Node = node,
            VersionNumber = 0,
            State = ContentVersionState.Draft,
            IsCurrentDraft = true,
            CreatedUtc = Now.AddHours(-2),
            PublishStartUtc = Now.AddMinutes(-1)
        });
        ctx.SaveChanges();
        return node.Id;
    }

    [Test]
    public async Task FindDueTenantAsync_ReturnsOnlyTenantScopedNodes()
    {
        var tenantNode = AddDue();
        AddDue(new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles", SiteId = Guid.NewGuid() });

        var due = await new ContentScheduleStore(TestContexts.Cms(_db)).FindDueTenantAsync(Now, 10);

        Assert.That(due.Select(a => a.NodeId), Is.EqualTo(new[] { tenantNode }));
        Assert.That(await new ContentScheduleStore(TestContexts.Cms(_db)).FindDueTenantAsync(Now, 0), Is.Empty);
    }

    [Test]
    public async Task Runner_HandlesTenantScopedSchedulesOnceAfterTheSitePasses()
    {
        var sites = Substitute.For<ISiteRegistry>();
        var site = Guid.NewGuid();
        sites.SiteIds.Returns([site]);

        var store = Substitute.For<IContentScheduleStore, ITenantScheduleStore>();
        var tenantStore = (ITenantScheduleStore)store;
        var tenantDue = new ScheduledAction(ScheduledActionKind.Publish, Guid.NewGuid(), "articles", Guid.NewGuid(), Now);
        store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        tenantStore.FindDueTenantAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([tenantDue]);

        var handler = Substitute.For<IAdminCrudHandler>();
        handler.SupportsPublishing.Returns(true);
        handler.PublishAsync(tenantDue.NodeId, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        var registry = Substitute.For<IContentWriteHandlerRegistry>();
        registry.GetHandler("articles").Returns(handler);

        using var services = new ServiceCollection()
            .AddSingleton(store)
            .AddSingleton<IContentScheduleStore>(store)
            .AddSingleton(registry)
            .AddScoped<IContentActorContext>(_ => Substitute.For<IContentActorContext>())
            .BuildServiceProvider();
        var runner = new ScheduledPublishingRunner(services.GetRequiredService<IServiceScopeFactory>(), sites);

        var done = await runner.RunOnceAsync();

        Assert.That(done, Is.EqualTo(1));
        await handler.Received(1).PublishAsync(tenantDue.NodeId, Arg.Any<CancellationToken>());
        await tenantStore.Received(1).FindDueTenantAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Runner_TenantPassFailure_IsAggregated()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([Guid.NewGuid()]);
        var store = Substitute.For<IContentScheduleStore, ITenantScheduleStore>();
        var tenantStore = (ITenantScheduleStore)store;
        store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        tenantStore.FindDueTenantAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("down"));

        using var services = new ServiceCollection()
            .AddSingleton(store)
            .AddSingleton<IContentScheduleStore>(store)
            .BuildServiceProvider();
        var runner = new ScheduledPublishingRunner(services.GetRequiredService<IServiceScopeFactory>(), sites);

        Assert.That(async () => await runner.RunOnceAsync(), Throws.TypeOf<AggregateException>());
    }

    [Test]
    public async Task Runner_TenantPassCancelled_Propagates()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([Guid.NewGuid()]);
        var store = Substitute.For<IContentScheduleStore, ITenantScheduleStore>();
        var tenantStore = (ITenantScheduleStore)store;
        store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        using var cts = new CancellationTokenSource();
        tenantStore.FindDueTenantAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<ScheduledAction>>>(_ =>
            {
                cts.Cancel();
                return Task.FromException<IReadOnlyList<ScheduledAction>>(new OperationCanceledException(cts.Token));
            });

        using var services = new ServiceCollection()
            .AddSingleton(store)
            .AddSingleton<IContentScheduleStore>(store)
            .BuildServiceProvider();
        var runner = new ScheduledPublishingRunner(services.GetRequiredService<IServiceScopeFactory>(), sites);

        Assert.That(() => runner.RunOnceAsync(cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task FindDueAsync_LeavesOutTenantScopedNodes()
    {
        AddDue();
        var site = Guid.NewGuid();
        var siteNode = AddDue(new ContentNode { Id = Guid.NewGuid(), ContentTypeKey = "articles", SiteId = site });

        var due = await new ContentScheduleStore(TestContexts.Cms(_db)).FindDueAsync(Now, 10);

        Assert.That(due.Select(a => a.NodeId), Is.EqualTo(new[] { siteNode }));
    }

    /// <summary>Runs once over two tenants, one site each; returns the (site, tenant) of every site and tenant pass.</summary>
    private static async Task<List<(Guid? Site, Guid? Tenant)>> PassesAsync(
        (Guid Tenant, Guid Site) first, (Guid Tenant, Guid Site) second, params Guid[] served)
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([first.Site, second.Site]);
        sites.TenantIds.Returns([first.Tenant, second.Tenant]);
        foreach (var (tenant, site) in new[] { first, second })
        {
            sites.TenantOfSite(site).Returns(tenant);
            sites.SiteIdsOfTenant(tenant).Returns([site]);
        }

        var passes = new List<(Guid?, Guid?)>();
        IReadOnlyList<ScheduledAction> Pass()
        {
            passes.Add((new SiteScope().SiteId, TenantOverrideScope.TenantId));
            return [];
        }
        var store = Substitute.For<IContentScheduleStore, ITenantScheduleStore>();
        store.FindDueAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(_ => Pass());
        ((ITenantScheduleStore)store).FindDueTenantAsync(Arg.Any<DateTime>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(_ => Pass());

        using var services = new ServiceCollection().AddSingleton<IContentScheduleStore>(store).BuildServiceProvider();
        await new ScheduledPublishingRunner(services.GetRequiredService<IServiceScopeFactory>(), sites,
            Options.Create(new TenancyOptions { Served = served.Select(id => id.ToString()).ToList() })).RunOnceAsync();
        return passes;
    }

    [Test]
    public async Task Runner_RunsATenantPassInEveryTenantsDatabase()
    {
        var (main, other) = ((TenantDefaults.DefaultTenantId, Guid.NewGuid()), (Guid.NewGuid(), Guid.NewGuid()));

        var passes = await PassesAsync(main, other);

        Assert.That(passes, Is.EqualTo(new (Guid?, Guid?)[]
        {
            (main.Item2, null), (other.Item2, null), (null, main.Item1), (null, other.Item1),
        }));
    }

    [Test]
    public async Task Runner_RunsOnlyWhatTheHostServes()
    {
        var (main, other) = ((TenantDefaults.DefaultTenantId, Guid.NewGuid()), (Guid.NewGuid(), Guid.NewGuid()));

        var passes = await PassesAsync(main, other, other.Item1);

        Assert.That(passes, Is.EqualTo(new (Guid?, Guid?)[] { (other.Item2, null), (null, other.Item1) }));
    }
}
