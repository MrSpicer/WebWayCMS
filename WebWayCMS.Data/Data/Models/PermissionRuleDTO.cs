namespace WebWayCMS.Data.Models;

/// <summary>
/// One permission rule: it allows or denies a permission to a role, on a target, in a scope, under optional conditions.
/// A role rule (no <see cref="NodeId"/>) is kept in the main database and copied to each tenant database it applies to;
/// an item rule is kept in the database of the item.
/// </summary>
public record PermissionRuleDTO
{
    public const int RoleNameMaxLength = 256;
    public const int PermissionMaxLength = 128;
    public const int TargetKeyMaxLength = 200;
    public const int CultureMaxLength = 32;
    public const int SegmentMaxLength = 64;

    public Guid Id { get; set; }

    /// <summary>The role the rule is for, by name, or a reserved holder (<c>PermissionHolders</c>).</summary>
    public string RoleName { get; set; } = string.Empty;

    /// <summary>The permission key: a content action, a named permission, or <c>*</c> for every permission.</summary>
    public string Permission { get; set; } = string.Empty;

    public PermissionEffect Effect { get; set; }

    public PermissionRuleScope Scope { get; set; }

    /// <summary>The tenant or site id, by <see cref="Scope"/>; null for a system rule.</summary>
    public Guid? ScopeId { get; set; }

    public PermissionTargetKind TargetKind { get; set; }

    /// <summary>The content type key, <c>{contentType}/{field}</c>, widget or page type name; null for everything and items.</summary>
    public string? TargetKey { get; set; }

    /// <summary>The item of an item rule; null otherwise.</summary>
    public Guid? NodeId { get; set; }

    /// <summary>Which items an item rule covers.</summary>
    public PermissionItemCoverage Coverage { get; set; }

    /// <summary>Only for content the user created.</summary>
    public bool OwnContentOnly { get; set; }

    /// <summary>Only for this culture; null for every one.</summary>
    public string? Culture { get; set; }

    /// <summary>Only for this segment; null for every one.</summary>
    public string? Segment { get; set; }

    /// <summary>Only for versions in this state; null for every state.</summary>
    public ContentVersionState? VersionState { get; set; }

    public DateTime CreatedUtc { get; set; }
}
