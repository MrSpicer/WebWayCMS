using System.Security.Claims;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>Whether a user may use a content permission on one existing item, with its type, creator and parents looked up.</summary>
public interface IItemPermissions
{
    /// <summary>
    /// Whether <paramref name="user"/> may use <paramref name="permission"/> on <paramref name="nodeId"/> in the default
    /// variant, its version in <paramref name="state"/> (the item's current draft's state when null); false for an unknown item.
    /// </summary>
    Task<bool> AllowsAsync(ClaimsPrincipal? user, string permission, Guid nodeId, ContentVersionState? state = null, CancellationToken ct = default);
}
