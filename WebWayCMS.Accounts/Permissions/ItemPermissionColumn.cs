using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// A column of an item's permission grid: a permission key (<c>*</c> for all) and its English name.
/// </summary>
/// <param name="ChildContentType">
/// When set, what a role inherits is asked for a new item of this type inside the item, not for the item itself: adding to a
/// zone, or anything on a zone (its widgets are what is checked, never the zone).
/// </param>
/// <param name="State">The version state the inherited result is asked in; null for the item's current draft's.</param>
public sealed record ItemPermissionColumn(
    string Permission, string DisplayName, string? ChildContentType = null, ContentVersionState? State = null);
