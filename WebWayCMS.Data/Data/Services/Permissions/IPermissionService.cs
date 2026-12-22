namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Answers whether a permission is allowed, and which rule decided, for the current actor or a given subject on the current
/// site. The rules are read per request from the current tenant's database through the data cache, so a change applies at
/// once.
/// </summary>
public interface IPermissionService
{
    /// <summary>The decision for the current actor: the system is always allowed.</summary>
    Task<PermissionDecision> CheckAsync(PermissionRequest request, CancellationToken ct = default);

    /// <summary>The decision for <paramref name="subject"/>.</summary>
    Task<PermissionDecision> CheckAsync(PermissionSubject subject, PermissionRequest request, CancellationToken ct = default);

    /// <summary>The decisions for the current actor, one per request, in order, from one read of the rules.</summary>
    Task<IReadOnlyList<PermissionDecision>> CheckManyAsync(IReadOnlyList<PermissionRequest> requests, CancellationToken ct = default);

    /// <summary>The rules read once for the current actor on the current site, to decide many requests in memory.</summary>
    Task<PermissionEvaluator> EvaluatorAsync(CancellationToken ct = default);

    /// <summary>
    /// The evaluator for <paramref name="subject"/> rather than the current actor (an anonymous visitor, to tell whether
    /// a response may be cached publicly), with the current tenant and site; unrestricted for a system Admin.
    /// </summary>
    Task<PermissionEvaluator> EvaluatorAsync(PermissionSubject subject, CancellationToken ct = default);

    /// <summary>Whether the current actor may use <paramref name="permission"/>, a named permission, on the current site.</summary>
    Task<bool> IsAllowedAsync(string permission, CancellationToken ct = default);
}
