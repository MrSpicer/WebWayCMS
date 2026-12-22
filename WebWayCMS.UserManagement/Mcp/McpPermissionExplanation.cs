namespace WebWayCMS.Mcp;

/// <summary>
/// What <c>explain_permission</c> returns: whether it is allowed, why (<c>Rule</c>, <c>NoRule</c>, <c>PublishedIsPublic</c>,
/// <c>SystemAdmin</c>, …), the rule that decided, and for an item rule the item it is on and whether that is a parent of the one
/// asked about.
/// </summary>
public sealed record McpPermissionExplanation(
    bool Allowed, string Reason, McpPermissionRule? Rule, string? RuleItemTitle, bool RuleOnParent);
