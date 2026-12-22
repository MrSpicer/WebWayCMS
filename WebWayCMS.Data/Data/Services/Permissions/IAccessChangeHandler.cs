namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Told after an action changed roles, users' roles, permission rules or limited API tokens (an audit log add-on, for one).
/// One event per action, after its commits; handlers run in registration order on a fresh DI scope, and a handler's
/// exception is logged and never fails the action or the other handlers. Nothing is stored or retried: a handler that must
/// not lose an event keeps its own outbox. Register with <c>IWebWayCmsBuilder.AddAccessChangeHandler&lt;T&gt;()</c> (scoped).
/// </summary>
public interface IAccessChangeHandler
{
    Task HandleAsync(AccessChangeEvent accessEvent, CancellationToken ct = default);
}
