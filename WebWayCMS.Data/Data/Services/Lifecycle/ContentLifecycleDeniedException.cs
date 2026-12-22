namespace WebWayCMS.Data.Services.Lifecycle;

/// <summary>
/// A guard refused a write nested in a user's action (one item of a cascade). Thrown out of the nested call so the whole
/// action stops and rolls back; the outermost run turns it into its refusal. Never escapes <see cref="IContentLifecycle.RunAsync{T}"/>.
/// </summary>
public sealed class ContentLifecycleDeniedException(string reason) : Exception(reason);
