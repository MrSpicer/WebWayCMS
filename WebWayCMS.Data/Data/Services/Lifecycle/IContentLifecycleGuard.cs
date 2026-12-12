namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// Asked before a content action runs whether it may. Every registered guard is asked, in registration order;
/// the first refusal wins and the action does not run. Register with
/// <c>IWebWayCmsBuilder.AddLifecycleGuard&lt;T&gt;()</c> (scoped).
/// </summary>
/// <remarks>
/// Guards are asked once per action, for the item the caller acted on: the zone items a page publish puts live
/// are covered by the page's check. The system actor (<see cref="ContentActor.IsSystem"/>) is asked about too.
/// </remarks>
public interface IContentLifecycleGuard
{
    Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default);
}
