using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// The admin's authorization guard (admin mode): the role rule of the content type's admin handler. Publish and
/// unpublish need its <see cref="IAdminCrudHandler.PublishRoles"/>, a page-history revert or discard needs Admin,
/// every other action its <see cref="IAdminCrudHandler.WriteRoles"/>; a type with no handler is Admin only. The
/// system actor is always allowed.
/// </summary>
public sealed class RoleLifecycleGuard : IContentAuthorizationGuard
{
    private readonly IAdminHandlerRegistry _registry;

    public RoleLifecycleGuard(IAdminHandlerRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Actor.IsSystem)
            return Task.FromResult(ContentGuardDecision.Allow);

        var allowed = RoleAccess.Allows(RolesFor(request), request.Actor.Principal);
        return Task.FromResult(allowed
            ? ContentGuardDecision.Allow
            : ContentGuardDecision.Deny(ContentLifecycle.DeniedMessage(request.Action)));
    }

    /// <summary>The roles the request needs; null means Admin only (see <see cref="RoleAccess.Allows"/>).</summary>
    private string[]? RolesFor(ContentLifecycleRequest request)
        => _registry.GetHandler(request.ContentTypeKey) is { } handler ? RolesFor(handler, request.Action) : null;

    /// <summary>
    /// The roles <paramref name="action"/> on <paramref name="handler"/>'s type needs; null means Admin only. The one
    /// role rule, also applied directly by a caller built without the gate.
    /// </summary>
    public static string[]? RolesFor(IAdminCrudHandler handler, ContentLifecycleAction action)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return action switch
        {
            ContentLifecycleAction.Revert or ContentLifecycleAction.Discard => null,
            ContentLifecycleAction.Publish or ContentLifecycleAction.Unpublish => handler.PublishRoles,
            _ => handler.WriteRoles
        };
    }
}
