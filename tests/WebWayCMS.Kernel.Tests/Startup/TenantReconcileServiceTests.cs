using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class TenantReconcileServiceTests
{
    private ITenantProvisioner _tenants = null!;

    [SetUp]
    public void SetUp() => _tenants = Substitute.For<ITenantProvisioner>();

    private TenantReconcileService New(TimeSpan interval)
        => new(_tenants, Options.Create(new TenancyOptions { ReconcileInterval = interval }));

    [Test]
    public void NullArguments_Throw()
    {
        Assert.That(() => new TenantReconcileService(null!, Options.Create(new TenancyOptions())), Throws.ArgumentNullException);
        Assert.That(() => new TenantReconcileService(_tenants, null!, TimeProvider.System), Throws.ArgumentNullException);
    }

    [Test]
    public async Task ItRunsAgain_AfterAFailure_UntilTheHostStops()
    {
        var runs = 0;
        var third = new TaskCompletionSource();
        _tenants.ReconcileAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (++runs == 3)
                third.TrySetResult();
            return runs == 1 ? Task.FromException(new InvalidOperationException("down")) : Task.CompletedTask;
        });
        using var service = New(TimeSpan.FromMilliseconds(5));

        await service.StartAsync(default);
        await third.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await service.StopAsync(default);

        Assert.That(service.ExecuteTask!.IsCompletedSuccessfully, Is.True);
    }

    [Test]
    public async Task NoInterval_NeverRuns()
    {
        using var service = New(TimeSpan.Zero);

        await service.StartAsync(default);
        await service.ExecuteTask!;

        await _tenants.DidNotReceiveWithAnyArgs().ReconcileAsync(default);
    }

    [Test]
    public void RunOnce_WhileStopping_LetsTheCancellationThrough()
    {
        using var stopping = new CancellationTokenSource();
        stopping.Cancel();
        _tenants.ReconcileAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException());
        using var service = New(TimeSpan.Zero);

        Assert.That(() => service.RunOnceAsync(stopping.Token), Throws.InstanceOf<OperationCanceledException>());
    }
}
