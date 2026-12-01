using WebWayCMS.Forms;

namespace WebWayCMS.Services.WidgetInheritance;

/// <summary>
/// The "inherit from parent" choices a widget configuration form offers (admin mode): per relation field, the
/// subjects the item's actual ancestors render, and their one-hop relations, that the field can take.
/// </summary>
public interface IWidgetInheritOptionsProvider
{
    /// <summary>
    /// The options for widget <paramref name="componentName"/> as the item <paramref name="itemNodeId"/> (editing)
    /// or as a new item in <paramref name="zoneNodeId"/> (adding), keyed by property name (case-insensitive).
    /// A field with no options is left out; a top-level item has none.
    /// </summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>> GetOptionsAsync(
        string componentName, Guid? itemNodeId, Guid? zoneNodeId, CancellationToken ct = default);

    /// <summary>The options for <paramref name="configurationType"/> under <paramref name="ancestors"/> (nearest first).</summary>
    IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>> GetOptions(
        Type configurationType, IReadOnlyList<WidgetAncestor> ancestors);
}
