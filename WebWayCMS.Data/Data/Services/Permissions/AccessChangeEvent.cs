namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// The access changes one action committed (a request, an MCP tool call, a boot step), told to every
/// <see cref="IAccessChangeHandler"/> once the action ends.
/// </summary>
/// <param name="Changes">What changed, in order.</param>
/// <param name="ActorUserId">The user who made the changes; null for the system (the seeder, a boot step).</param>
/// <param name="ActorTokenId">The API token the user called through (MCP), if any.</param>
/// <param name="SiteId">The site the action ran on, if any.</param>
/// <param name="TenantId">The tenant the action ran on, if known.</param>
/// <param name="OccurredUtc">When the first change was committed.</param>
public sealed record AccessChangeEvent(
    IReadOnlyList<AccessChange> Changes, string? ActorUserId, Guid? ActorTokenId, Guid? SiteId, Guid? TenantId, DateTime OccurredUtc);
