namespace WebWayCMS.Data.Models;

/// <summary>Which items an item rule covers.</summary>
public enum PermissionItemCoverage
{
    /// <summary>The item and everything under it.</summary>
    ItemAndDescendants = 0,

    /// <summary>The item only.</summary>
    Item = 1,

    /// <summary>Everything under the item, not the item itself.</summary>
    Descendants = 2
}
