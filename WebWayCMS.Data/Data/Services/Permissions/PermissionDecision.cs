using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>What the evaluator decided, and the rule that decided it when one did.</summary>
public sealed record PermissionDecision(bool Allowed, PermissionDecisionReason Reason, PermissionRuleDTO? Rule = null);
