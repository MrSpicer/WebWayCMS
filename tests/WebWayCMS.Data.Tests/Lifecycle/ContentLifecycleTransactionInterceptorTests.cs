using System.Data.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class ContentLifecycleTransactionInterceptorTests
{
    private readonly ContentLifecycleTransactionInterceptor _interceptor = new();

    private static TransactionEndEventData Ended(DbContext? ctx) => new(
        null!, (_, _) => "", Substitute.For<DbTransaction>(), ctx, Guid.NewGuid(), Guid.NewGuid(), false,
        DateTimeOffset.UtcNow, TimeSpan.Zero);

    private static TransactionErrorEventData Failed(DbContext? ctx) => new(
        null!, (_, _) => "", Substitute.For<DbTransaction>(), ctx, Guid.NewGuid(), Guid.NewGuid(), false, "err",
        new InvalidOperationException("boom"), DateTimeOffset.UtcNow, TimeSpan.Zero);

    /// <summary>A gate on an in-transaction context with one write pending outside any run.</summary>
    private static async Task<LifecycleHarness> PendingAsync()
    {
        var harness = new LifecycleHarness(TestContexts.CmsInTransaction(TestContexts.NewDb()));
        await harness.Lifecycle.RecordAsync(LifecycleHarness.Change($"t-{Guid.NewGuid():N}"));
        return harness;
    }

    [Test]
    public async Task TransactionCommittedAsync_DispatchesThePendingWrites()
    {
        var harness = await PendingAsync();

        await _interceptor.TransactionCommittedAsync(null!, Ended(harness.Context));

        Assert.That(harness.Events, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TransactionCommitted_DispatchesThePendingWrites()
    {
        var harness = await PendingAsync();

        _interceptor.TransactionCommitted(null!, Ended(harness.Context));

        Assert.That(harness.Events, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TransactionRolledBackAsync_DropsThePendingWrites()
    {
        var harness = await PendingAsync();

        await _interceptor.TransactionRolledBackAsync(null!, Ended(harness.Context));
        await harness.Lifecycle.OnTransactionCommittedAsync();

        Assert.That(harness.Events, Is.Empty);
    }

    [Test]
    public async Task TransactionRolledBack_DropsThePendingWrites()
    {
        var harness = await PendingAsync();

        _interceptor.TransactionRolledBack(null!, Ended(harness.Context));
        await harness.Lifecycle.OnTransactionCommittedAsync();

        Assert.That(harness.Events, Is.Empty);
    }

    [Test]
    public async Task TransactionFailedAsync_DropsThePendingWrites()
    {
        var harness = await PendingAsync();

        await _interceptor.TransactionFailedAsync(null!, Failed(harness.Context));
        await harness.Lifecycle.OnTransactionCommittedAsync();

        Assert.That(harness.Events, Is.Empty);
    }

    [Test]
    public async Task TransactionFailed_DropsThePendingWrites()
    {
        var harness = await PendingAsync();

        _interceptor.TransactionFailed(null!, Failed(harness.Context));
        await harness.Lifecycle.OnTransactionCommittedAsync();

        Assert.That(harness.Events, Is.Empty);
    }

    [Test]
    public async Task EveryHook_AContextWithoutAGate_DoesNothing()
    {
        using var ctx = TestContexts.Cms(TestContexts.NewDb());

        await Assert.DoesNotThrowAsync(async () =>
        {
            await _interceptor.TransactionCommittedAsync(null!, Ended(ctx));
            _interceptor.TransactionCommitted(null!, Ended(ctx));
            await _interceptor.TransactionRolledBackAsync(null!, Ended(ctx));
            _interceptor.TransactionRolledBack(null!, Ended(ctx));
            await _interceptor.TransactionFailedAsync(null!, Failed(ctx));
            _interceptor.TransactionFailed(null!, Failed(ctx));
        });
    }
}
