using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// A rule in a content seed document's <c>permissions</c> block. <see cref="Id"/> is its stable seed key; <see cref="Item"/>
/// is an item's node id or <c>@seed:{id}</c> of a seeded item (the rule is then on that item); <see cref="Scope"/> is
/// <c>site</c> (the default), <c>tenant</c> or <c>global</c>.
/// </summary>
public sealed record ContentSeedPermissionRule
{
    public Guid Id { get; init; }
    public string? Role { get; init; }
    public string? Permission { get; init; }
    public PermissionEffect Effect { get; init; }
    public PermissionTargetKind Target { get; init; }
    public string? TargetKey { get; init; }
    public string? Item { get; init; }
    public PermissionItemCoverage Coverage { get; init; }
    public string? Scope { get; init; }
    public bool OwnContentOnly { get; init; }
    public string? Culture { get; init; }
    public string? Segment { get; init; }
    public ContentVersionState? VersionState { get; init; }
}
