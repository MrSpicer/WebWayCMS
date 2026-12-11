using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WebWayCMS.Data.Tests;

/// <summary>
/// Fails every save with the <see cref="DbUpdateException"/> a database raises on a duplicate key, first running
/// <c>winner</c> (once) — e.g. a write through another context — to stand in for a concurrent writer that got there
/// between the caller's existence check and its insert. With no winner, the save simply fails.
/// </summary>
internal sealed class RacingSaveInterceptor : SaveChangesInterceptor
{
    private Func<Task>? _winner;

    public RacingSaveInterceptor(Func<Task>? winner = null) => _winner = winner;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var winner = _winner;
        _winner = null;
        if (winner != null)
            await winner();
        throw new DbUpdateException("duplicate key value violates unique constraint");
    }
}
