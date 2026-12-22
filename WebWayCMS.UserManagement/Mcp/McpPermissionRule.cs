using WebWayCMS.Data.Models;

namespace WebWayCMS.Mcp;

/// <summary>A permission rule as the MCP tools show it: names instead of numbers, an item rule's item and coverage.</summary>
public sealed record McpPermissionRule(
    Guid Id,
    string Role,
    string Permission,
    string Effect,
    string Scope,
    string Target,
    string? TargetKey,
    Guid? NodeId,
    string? Coverage,
    bool OwnContentOnly,
    string? Culture,
    string? Segment,
    string? VersionState)
{
    /// <summary>The rule <paramref name="rule"/> describes.</summary>
    public static McpPermissionRule From(PermissionRuleDTO rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new McpPermissionRule(
            rule.Id,
            rule.RoleName,
            rule.Permission,
            rule.Effect.ToString().ToLowerInvariant(),
            PermissionToolset.ScopeName(rule.Scope),
            rule.TargetKind.ToString().ToLowerInvariant(),
            rule.TargetKey,
            rule.NodeId,
            rule.NodeId == null ? null : PermissionToolset.CoverageName(rule.Coverage),
            rule.OwnContentOnly,
            rule.Culture,
            rule.Segment,
            rule.VersionState?.ToString());
    }
}
