using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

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
}
