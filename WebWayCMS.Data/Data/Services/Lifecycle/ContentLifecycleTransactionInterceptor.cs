using System.Data.Common;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// Tells the context's <see cref="ContentLifecycle"/> when its transaction ends: a commit makes the writes recorded
/// inside it count (and raises their events), a rollback or failure drops them. Npgsql has no nested transactions,
/// so this is always the outermost one.
/// </summary>
public sealed class ContentLifecycleTransactionInterceptor : DbTransactionInterceptor
{
    public override async Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (ContentLifecycle.For(eventData.Context) is { } lifecycle)
            await lifecycle.OnTransactionCommittedAsync();
    }

    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
        => ContentLifecycle.For(eventData.Context)?.OnTransactionCommittedAsync().GetAwaiter().GetResult();

    public override Task TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        ContentLifecycle.For(eventData.Context)?.OnTransactionEnded();
        return Task.CompletedTask;
    }

    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
        => ContentLifecycle.For(eventData.Context)?.OnTransactionEnded();

    public override Task TransactionFailedAsync(
        DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ContentLifecycle.For(eventData.Context)?.OnTransactionEnded();
        return Task.CompletedTask;
    }

    public override void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData)
        => ContentLifecycle.For(eventData.Context)?.OnTransactionEnded();
}
