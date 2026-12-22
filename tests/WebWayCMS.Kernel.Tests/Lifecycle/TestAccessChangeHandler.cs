using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Host.Tests.Lifecycle;

/// <summary>A host's access change handler (does nothing).</summary>
internal sealed class TestAccessChangeHandler : IAccessChangeHandler
{
    public Task HandleAsync(AccessChangeEvent accessEvent, CancellationToken ct = default) => Task.CompletedTask;
}
