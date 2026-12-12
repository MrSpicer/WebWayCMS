namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// Told after a content action committed. Handlers run in registration order, on a fresh DI scope, after the
/// outermost commit; a handler's exception is logged and never fails the action or the other handlers. Register
/// with <c>IWebWayCmsBuilder.AddLifecycleHandler&lt;T&gt;()</c> (scoped). A handler's own content writes are new
/// actions and pass the gate like any other.
/// </summary>
public interface IContentLifecycleHandler
{
    Task HandleAsync(ContentLifecycleEvent lifecycleEvent, CancellationToken ct = default);
}
