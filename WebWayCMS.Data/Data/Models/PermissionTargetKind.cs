namespace WebWayCMS.Data.Models;

/// <summary>What a permission rule applies to, from the widest to the narrowest.</summary>
public enum PermissionTargetKind
{
    /// <summary>Everything: every content type, component and named permission.</summary>
    Everything = 0,

    /// <summary>One content type, by its key.</summary>
    ContentType = 1,

    /// <summary>One field of a content type: <c>{contentType}/{field}</c>.</summary>
    Field = 2,

    /// <summary>One widget, by its component name.</summary>
    Widget = 3,

    /// <summary>One page type, by its controller name.</summary>
    PageType = 4,

    /// <summary>One item, by its node id (<see cref="PermissionRuleDTO.NodeId"/>).</summary>
    Item = 5
}
