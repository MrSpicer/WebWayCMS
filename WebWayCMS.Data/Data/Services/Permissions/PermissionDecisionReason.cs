namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Why the evaluator decided as it did.</summary>
public enum PermissionDecisionReason
{
    /// <summary>No rule applies, so the permission is denied.</summary>
    NoRule = 0,

    /// <summary>A rule decided (<see cref="PermissionDecision.Rule"/>).</summary>
    Rule = 1,

    /// <summary>A system Admin, who is never checked.</summary>
    SystemAdmin = 2,

    /// <summary>The system itself (seeding, scheduled work, registrations).</summary>
    System = 3,

    /// <summary>No rule applies, and published content is public.</summary>
    PublishedIsPublic = 4,

    /// <summary>The permission is outside the subject's limit (a limited API token).</summary>
    TokenLimit = 5
}
