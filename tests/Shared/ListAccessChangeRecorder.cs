using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Tests.Shared;

/// <summary>An access change recorder for tests: keeps every change it is given, in order.</summary>
internal sealed class ListAccessChangeRecorder : IAccessChangeRecorder
{
    public List<AccessChange> Changes { get; } = [];

    public void Record(AccessChange change) => Changes.Add(change);
}
