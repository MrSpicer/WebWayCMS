namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// A lifecycle guard that decides who may write content (the admin's role rule, or a host's own rule for a public
/// form). Asked by <see cref="AuthorizationLifecycleGuard"/>, which refuses every write that is not the system's while
/// none is registered. Register with <c>IWebWayCmsBuilder.AddAuthorizationGuard&lt;T&gt;()</c> (scoped).
/// </summary>
/// <remarks>An ordinary <see cref="IContentLifecycleGuard"/> can only add refusals; it never opens writes by itself.</remarks>
public interface IContentAuthorizationGuard : IContentLifecycleGuard
{
}
