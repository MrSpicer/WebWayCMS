using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>A content type's items the user may use a permission on, whatever the item: those in <paramref name="State"/>, all or only their own.</summary>
/// <param name="Own">True for only the user's own items, false for only other people's, null for both.</param>
public sealed record ContentPermissionGrant(ContentVersionState State, bool? Own);
