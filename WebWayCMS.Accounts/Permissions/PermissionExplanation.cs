using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// Why a subject is allowed or denied: the decision (with the rule that decided, if any) and, for an item rule, the item it
/// is on (<see cref="RuleItem"/>, unless the user may not view it) and whether that item is a parent of the one asked about.
/// <see cref="ErrorMessage"/> is set instead when the subject could not be found.
/// </summary>
public sealed record PermissionExplanation(
    PermissionDecision? Decision,
    ContentItemLabel? RuleItem = null,
    bool RuleOnParent = false,
    string? ErrorMessage = null)
{
    public static PermissionExplanation Failed(string message) => new(null, ErrorMessage: message);

    /// <summary>The rule that decided, if a rule did.</summary>
    public PermissionRuleDTO? Rule => Decision?.Rule;
}
