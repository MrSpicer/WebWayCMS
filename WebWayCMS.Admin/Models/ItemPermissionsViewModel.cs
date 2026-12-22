using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Permissions;

/// <summary>An item's Permissions screen: its rules, the roles a rule can name, and an explanation when one was asked for.</summary>
public sealed class ItemPermissionsViewModel
{
    public required string ContentType { get; init; }
    public required Guid NodeId { get; init; }
    public required string Title { get; init; }
    public IReadOnlyList<PermissionRuleDTO> Rules { get; init; } = [];

    /// <summary>The roles, then Signed-in users and Everyone.</summary>
    public IReadOnlyList<string> Holders { get; init; } = [];

    public string? ExplainRole { get; init; }
    public string? ExplainUser { get; init; }
    public string? ExplainPermission { get; init; }
    public PermissionExplanation? Explanation { get; init; }

    /// <summary>This screen's own URL, to come back to after a post.</summary>
    public string CurrentUrl { get; init; } = string.Empty;
}
