namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Collects the access changes of the current action (the DI scope: a request, an MCP tool call, a boot step) and tells
/// the <see cref="IAccessChangeHandler"/>s once the scope ends. A service records a change only after it committed it.
/// </summary>
public interface IAccessChangeRecorder
{
    void Record(AccessChange change);
}
