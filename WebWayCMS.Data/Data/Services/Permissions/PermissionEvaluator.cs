namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// The rules of the current tenant read once, for one subject on the current site, to decide many requests in memory.
/// A null <see cref="Subject"/> is the system, which is always allowed.
/// </summary>
public sealed record PermissionEvaluator(PermissionSubject? Subject, PermissionRuleSet Rules, Guid? TenantId, Guid? SiteId)
{
    private static readonly PermissionDecision SystemDecision = new(true, PermissionDecisionReason.System);

    /// <summary>The system or a system Admin with no limit: every request is allowed.</summary>
    public bool IsUnrestricted => Subject is null || Subject.HasAllRights;

    /// <summary>The decision for <paramref name="request"/>.</summary>
    public PermissionDecision Decide(PermissionRequest request)
        => Subject is null ? SystemDecision : Rules.Evaluate(Subject, request, TenantId, SiteId);
}
