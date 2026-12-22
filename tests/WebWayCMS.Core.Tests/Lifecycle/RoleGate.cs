using System.Security.Claims;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Core.Tests.Lifecycle;

/// <summary>
/// A lifecycle gate for controller and tool tests: allows an operation when the caller is in one of the roles set for
/// its content type (<see cref="Allow"/>; publishing may name its own), Admin only when none were set.
/// </summary>
internal sealed class RoleGate : IContentLifecycle
{
    private readonly Func<ClaimsPrincipal?> _user;
    private readonly Dictionary<string, string[]> _write = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> _publish = new(StringComparer.Ordinal);

    public RoleGate(Func<ClaimsPrincipal?> user)
    {
        _user = user;
    }

    public List<ContentOperation> Asked { get; } = [];

    /// <summary>Lets <paramref name="writeRoles"/> write <paramref name="contentType"/>, and publish it unless <paramref name="publishRoles"/> is given.</summary>
    public RoleGate Allow(string contentType, string[] writeRoles, string[]? publishRoles = null)
    {
        _write[contentType] = writeRoles;
        if (publishRoles != null)
            _publish[contentType] = publishRoles;
        else
            _publish.Remove(contentType);
        return this;
    }

    public Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
    {
        Asked.Add(operation);
        return Task.FromResult(Allows(operation) ? ContentGuardDecision.Allow : ContentGuardDecision.Deny("Not allowed."));
    }

    public Task<T> RunAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        => Allows(operation) ? work(ct) : Task.FromResult(denied("Not allowed."));

    public Task<T> RunAsSystemAsync<T>(
        ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
        => work(ct);

    private bool Allows(ContentOperation operation)
    {
        var publishing = operation.Action is ContentLifecycleAction.Publish or ContentLifecycleAction.Unpublish;
        var roles = publishing && _publish.TryGetValue(operation.ContentTypeKey, out var p) ? p
            : _write.TryGetValue(operation.ContentTypeKey, out var w) ? w
            : ["Admin"];
        var user = _user();
        return user != null && roles.Any(user.IsInRole);
    }
}
