using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Scheduling;

namespace WebWayCMS.Host.Tests.Scheduling;

[TestFixture]
public class ScheduledPublishingServiceTests
{
    private sealed class TestableService : ScheduledPublishingService
    {
        public TestableService(IScheduledPublishingRunner runner, TimeSpan interval)
            : base(runner, Options.Create(new ScheduledPublishingOptions { PollInterval = interval }))
        {
        }

        public PeriodicTimer? Timer { get; private set; }

        public Task Run(CancellationToken ct) => ExecuteAsync(ct);

        protected override PeriodicTimer CreateTimer(TimeSpan interval) => Timer = base.CreateTimer(interval);
    }

    [Test]
    public void Ctor_NullArguments_Throw()
    {
        var runner = Substitute.For<IScheduledPublishingRunner>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new ScheduledPublishingService(null!, Options.Create(new ScheduledPublishingOptions())), Throws.ArgumentNullException);
            Assert.That(() => new ScheduledPublishingService(runner, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Execute_RunsAtStart_ThenEveryInterval_UntilStopped()
    {
        var runner = Substitute.For<IScheduledPublishingRunner>();
        using var cts = new CancellationTokenSource();
        var runs = 0;
        runner.RunOnceAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (Interlocked.Increment(ref runs) == 3)
                cts.Cancel();
            return Task.FromResult(0);
        });

        await new TestableService(runner, TimeSpan.FromMilliseconds(10)).Run(cts.Token);

        Assert.That(runs, Is.EqualTo(3));
    }

    [Test]
    public async Task Execute_AFailingRun_IsLoggedAndSkipped()
    {
        var runner = Substitute.For<IScheduledPublishingRunner>();
        using var cts = new CancellationTokenSource();
        var runs = 0;
        runner.RunOnceAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (Interlocked.Increment(ref runs) == 2)
                cts.Cancel();
            return Task.FromException<int>(new InvalidOperationException("db down"));
        });

        await new TestableService(runner, TimeSpan.FromMilliseconds(10)).Run(cts.Token);

        Assert.That(runs, Is.EqualTo(2));
    }

    [Test]
    public async Task Execute_CancelledDuringARun_Returns()
    {
        var runner = Substitute.For<IScheduledPublishingRunner>();
        using var cts = new CancellationTokenSource();
        runner.RunOnceAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cts.Cancel();
            return Task.FromException<int>(new OperationCanceledException(cts.Token));
        });

        await new TestableService(runner, TimeSpan.FromMilliseconds(10)).Run(cts.Token);

        await runner.Received(1).RunOnceAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Execute_TimerDisposed_Stops()
    {
        var runner = Substitute.For<IScheduledPublishingRunner>();
        var service = new TestableService(runner, TimeSpan.FromHours(1));
        runner.RunOnceAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            service.Timer!.Dispose();
            return Task.FromResult(0);
        });

        await service.Run(CancellationToken.None);

        await runner.Received(1).RunOnceAsync(Arg.Any<CancellationToken>());
    }
}
