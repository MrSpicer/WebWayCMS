using System.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Editing;

namespace WebWayCMS.Host.Tests.Editing;

[TestFixture]
public class EditingAwarenessPruneServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

    private IEditorPresenceStore _presence = null!;
    private IContentActivityStore _activity = null!;
    private ServiceProvider _provider = null!;
    private int _passes;

    [SetUp]
    public void SetUp()
    {
        _passes = 0;
        _presence = Substitute.For<IEditorPresenceStore>();
        _activity = Substitute.For<IContentActivityStore>();
        _activity.PruneAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(_ => { Interlocked.Increment(ref _passes); return 0; });
        var services = new ServiceCollection();
        services.AddScoped(_ => _presence);
        services.AddScoped(_ => _activity);
        _provider = services.BuildServiceProvider();
    }

    [TearDown]
    public void TearDown() => _provider.Dispose();

    private sealed class TestableService : EditingAwarenessPruneService
    {
        public TestableService(IServiceScopeFactory scopes, IOptions<EditingAwarenessOptions> options, TimeProvider? time = null)
            : base(scopes, options, time)
        {
        }

        public PeriodicTimer? Timer { get; private set; }

        public Task Run(CancellationToken ct) => ExecuteAsync(ct);

        protected override PeriodicTimer CreateTimer(TimeSpan interval) => Timer = base.CreateTimer(interval);
    }

    private TestableService Service(TimeSpan? interval = null) => new(
        _provider.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new EditingAwarenessOptions { PruneInterval = interval ?? TimeSpan.FromMilliseconds(10) }),
        new FixedTimeProvider(Now));

    private static async Task WaitFor(Func<bool> condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)), "timed out waiting for condition");
            await Task.Delay(10);
        }
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var scopes = _provider.GetRequiredService<IServiceScopeFactory>();
        var empty = Substitute.For<IOptions<EditingAwarenessOptions>>();
        empty.Value.Returns((EditingAwarenessOptions)null!);
        Assert.Multiple(() =>
        {
            Assert.That(() => new EditingAwarenessPruneService(null!, Options.Create(new EditingAwarenessOptions())), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessPruneService(scopes, null!), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessPruneService(scopes, empty), Throws.ArgumentNullException);
            Assert.That(() => new EditingAwarenessPruneService(scopes, Options.Create(new EditingAwarenessOptions())), Throws.Nothing);
        });
    }

    [Test]
    public async Task PruneOnceAsync_RemovesExpiredPresenceAndOldActivity()
    {
        await Service().PruneOnceAsync();

        await _presence.Received(1).PruneAsync(
            Now - TimeSpan.FromSeconds(45) * EditingAwarenessPruneService.PresenceGraceMultiplier, Arg.Any<CancellationToken>());
        await _activity.Received(1).PruneAsync(Now - TimeSpan.FromDays(7), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteAsync_PrunesOnEveryTick_UntilCanceled()
    {
        var service = Service();
        using var cts = new CancellationTokenSource();
        var run = service.Run(cts.Token);

        await WaitFor(() => Volatile.Read(ref _passes) >= 2);
        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task ExecuteAsync_FailingPassIsSkipped_AndPruningContinues()
    {
        _presence.PruneAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("db down"), _ => Task.FromResult(0));
        var service = Service();
        using var cts = new CancellationTokenSource();
        var run = service.Run(cts.Token);

        await WaitFor(() => Volatile.Read(ref _passes) >= 1);
        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task ExecuteAsync_CanceledPass_Returns()
    {
        _presence.PruneAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException());

        await Service().Run(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(_passes, Is.Zero);
    }

    [Test]
    public async Task ExecuteAsync_TimerDisposed_StopsTheLoop()
    {
        var service = Service();
        var run = service.Run(CancellationToken.None);

        await WaitFor(() => Volatile.Read(ref _passes) >= 1);
        service.Timer!.Dispose();

        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task PruneOnceAsync_PrunesEveryServedTenantsDatabase_AFailingOneDoesNotStopTheRest()
    {
        var (first, second, unserved) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantIds.Returns([first, second, unserved]);
        var pruned = new List<Guid?>();
        _presence.PruneAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            pruned.Add(TenantOverrideScope.TenantId);
            return TenantOverrideScope.TenantId == first ? throw new InvalidOperationException("down") : 0;
        });
        var service = new EditingAwarenessPruneService(_provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new EditingAwarenessOptions()), new FixedTimeProvider(Now), sites,
            Options.Create(new TenancyOptions { Served = [first.ToString(), second.ToString()] }));

        Assert.That(async () => await service.PruneOnceAsync(), Throws.TypeOf<AggregateException>());

        Assert.Multiple(() =>
        {
            Assert.That(pruned, Is.EqualTo(new Guid?[] { first, second }));
            Assert.That(_passes, Is.EqualTo(1));
            Assert.That(TenantOverrideScope.TenantId, Is.Null);
        });
    }

    [Test]
    public void PruneOnceAsync_CancelledInATenant_StopsAtOnce()
    {
        var sites = Substitute.For<ISiteRegistry>();
        sites.TenantIds.Returns([Guid.NewGuid(), Guid.NewGuid()]);
        using var cts = new CancellationTokenSource();
        _presence.PruneAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns<int>(_ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });
        var service = new EditingAwarenessPruneService(_provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new EditingAwarenessOptions()), sites: sites);

        Assert.That(async () => await service.PruneOnceAsync(cts.Token), Throws.InstanceOf<OperationCanceledException>());
        _presence.Received(1).PruneAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }
}
