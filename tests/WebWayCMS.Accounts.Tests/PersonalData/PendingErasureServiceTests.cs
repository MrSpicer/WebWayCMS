using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class PendingErasureServiceTests
{
    private sealed class TestableService : PendingErasureService
    {
        public TestableService(IServiceScopeFactory scopes) : base(scopes)
        {
        }

        public PeriodicTimer? Timer { get; private set; }

        public Task Run(CancellationToken ct) => ExecuteAsync(ct);

        protected override PeriodicTimer CreateTimer(TimeSpan interval) => Timer = base.CreateTimer(TimeSpan.FromMilliseconds(10));
    }

    private static (TestableService Service, IPersonalDataService DataService, ServiceProvider Provider) Create(bool withService = true)
    {
        var data = Substitute.For<IPersonalDataService>();
        var services = new ServiceCollection();
        if (withService)
            services.AddScoped(_ => data);
        var provider = services.BuildServiceProvider();
        return (new TestableService(provider.GetRequiredService<IServiceScopeFactory>()), data, provider);
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.That(() => new PendingErasureService(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task RetryOnceAsync_WithoutService_ReturnsZero()
    {
        var (service, _, provider) = Create(withService: false);
        using var _ = provider;
        Assert.That(await service.RetryOnceAsync(), Is.Zero);
    }

    [Test]
    public async Task RetryOnceAsync_RunsPendingRetries()
    {
        var (service, data, provider) = Create();
        using var _ = provider;
        data.RetryPendingAsync(Arg.Any<CancellationToken>()).Returns(2);

        Assert.That(await service.RetryOnceAsync(), Is.EqualTo(2));
    }

    [Test]
    public async Task Execute_RunsAtStart_ThenEveryInterval_UntilStopped()
    {
        var (service, data, provider) = Create();
        using var _ = provider;
        using var cts = new CancellationTokenSource();
        var runs = 0;
        data.RetryPendingAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (Interlocked.Increment(ref runs) == 3)
                cts.Cancel();
            return Task.FromResult(0);
        });

        await service.Run(cts.Token);

        Assert.That(runs, Is.EqualTo(3));
    }

    [Test]
    public async Task Execute_AFailingPass_IsLoggedAndSkipped()
    {
        var (service, data, provider) = Create();
        using var _ = provider;
        using var cts = new CancellationTokenSource();
        var runs = 0;
        data.RetryPendingAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (Interlocked.Increment(ref runs) == 2)
                cts.Cancel();
            return Task.FromException<int>(new InvalidOperationException("db down"));
        });

        await service.Run(cts.Token);

        Assert.That(runs, Is.EqualTo(2));
    }

    [Test]
    public async Task Execute_CancelledDuringARun_Returns()
    {
        var (service, data, provider) = Create();
        using var _ = provider;
        using var cts = new CancellationTokenSource();
        data.RetryPendingAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cts.Cancel();
            return Task.FromException<int>(new OperationCanceledException(cts.Token));
        });

        await service.Run(cts.Token);

        await data.Received(1).RetryPendingAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Execute_TimerDisposed_Stops()
    {
        var (service, data, provider) = Create();
        using var _ = provider;
        data.RetryPendingAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            service.Timer!.Dispose();
            return Task.FromResult(0);
        });

        await service.Run(CancellationToken.None);

        await data.Received(1).RetryPendingAsync(Arg.Any<CancellationToken>());
    }
}
