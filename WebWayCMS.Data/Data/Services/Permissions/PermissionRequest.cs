using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// One question for the evaluator: may the subject use <see cref="Permission"/> here? Everything but the permission is
/// optional; what is known narrows which rules apply.
/// </summary>
public sealed record PermissionRequest(string Permission)
{
    /// <summary>The content type of the item, or of the item to create.</summary>
    public string? ContentType { get; init; }

    /// <summary>The item; null for a new item or a question about a type.</summary>
    public Guid? NodeId { get; init; }

    /// <summary>The item's parents, nearest first.</summary>
    public IReadOnlyList<Guid> Ancestors { get; init; } = [];

    /// <summary>
    /// A field of <see cref="ContentType"/>'s form, or with a component (<see cref="ComponentKind"/>) a setting of the component,
    /// by its camelCase name.
    /// </summary>
    public string? Field { get; init; }

    /// <summary>A widget (<see cref="PermissionTargetKind.Widget"/>) or page type (<see cref="PermissionTargetKind.PageType"/>).</summary>
    public PermissionTargetKind? ComponentKind { get; init; }

    /// <summary>The widget's component name or the page type's controller name.</summary>
    public string? ComponentKey { get; init; }

    /// <summary>The variant's culture and segment; empty for the default.</summary>
    public string? Culture { get; init; }

    public string? Segment { get; init; }

    /// <summary>The state of the version concerned.</summary>
    public ContentVersionState? State { get; init; }

    /// <summary>The id of the user who created the item.</summary>
    public string? CreatedBy { get; init; }
}
