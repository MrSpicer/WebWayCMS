using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace WebWayCMS.Data.Tests.Editing;

/// <summary>
/// Fails the first save with the <see cref="DbUpdateException"/> a duplicate key raises, after running
/// <c>winner</c> (a concurrent writer that got there first); later saves go through.
/// </summary>
internal sealed class FailFirstSaveInterceptor : SaveChangesInterceptor
{
    private Func<Task>? _winner;

    public FailFirstSaveInterceptor(Func<Task> winner) => _winner = winner;

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var winner = _winner;
        if (winner == null)
            return result;

        _winner = null;
        await winner();
        throw new DbUpdateException("duplicate key value violates unique constraint");
    }
}
