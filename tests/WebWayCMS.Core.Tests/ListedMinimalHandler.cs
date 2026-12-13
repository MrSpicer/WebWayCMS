using WebWayCMS.Controllers.Admin.Handlers;

namespace WebWayCMS.Core.Tests;

/// <summary>A <see cref="MinimalHandler"/> whose picker list holds <see cref="Items"/>, keeping every other interface default.</summary>
internal sealed class ListedMinimalHandler(params object[] items) : MinimalHandler, IAdminCrudHandler
{
    public IReadOnlyList<object> Items { get; } = items;

    public new Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default) => Task.FromResult<IEnumerable<object>>(Items);
}
