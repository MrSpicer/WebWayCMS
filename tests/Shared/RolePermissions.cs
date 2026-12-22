using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Tests.Shared;

/// <summary>
/// A permission service for tests: allows a permission to the roles <see cref="Grant"/> gave it, to Admins otherwise, and
/// keeps every request it is asked about.
/// </summary>
internal sealed class RolePermissions : IPermissionService
{
    private readonly Dictionary<string, string[]> _roles = new(StringComparer.Ordinal);

    public List<PermissionRequest> Asked { get; } = [];

    public RolePermissions Grant(string permission, params string[] roles)
    {
        _roles[permission] = roles;
        return this;
    }

    public Task<PermissionDecision> CheckAsync(PermissionSubject subject, PermissionRequest request, CancellationToken ct = default)
    {
        Asked.Add(request);
        var roles = _roles.TryGetValue(request.Permission, out var granted) ? granted : ["Admin"];
        var allowed = subject.IsSignedIn && roles.Any(subject.Roles.Contains);
        return Task.FromResult(new PermissionDecision(allowed, allowed ? PermissionDecisionReason.Rule : PermissionDecisionReason.NoRule));
    }

    public Task<PermissionDecision> CheckAsync(PermissionRequest request, CancellationToken ct = default)
        => throw new NotSupportedException("Tests check for an explicit subject.");

    public Task<IReadOnlyList<PermissionDecision>> CheckManyAsync(IReadOnlyList<PermissionRequest> requests, CancellationToken ct = default)
        => throw new NotSupportedException("Tests check for an explicit subject.");

    public Task<bool> IsAllowedAsync(string permission, CancellationToken ct = default)
        => throw new NotSupportedException("Tests check for an explicit subject.");

    public Task<PermissionEvaluator> EvaluatorAsync(CancellationToken ct = default)
        => throw new NotSupportedException("Tests check for an explicit subject.");

    public Task<PermissionEvaluator> EvaluatorAsync(PermissionSubject subject, CancellationToken ct = default)
        => throw new NotSupportedException("Tests check for an explicit subject.");
}
