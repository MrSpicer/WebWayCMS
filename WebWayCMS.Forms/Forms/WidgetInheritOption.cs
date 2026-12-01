namespace WebWayCMS.Forms;

/// <summary>
/// One "inherit from parent" choice offered for a relation field on a widget configuration form, e.g.
/// <c>FAQ › Topics</c>: the binding it stores, the label shown for it, and the items it resolves to for the
/// parent's configured content (empty when unknown, e.g. a parent that picks its content from the URL), so a
/// single-valued field can pick one of them instead of the first.
/// </summary>
public sealed record WidgetInheritOption(InheritBinding Binding, string Label)
{
    public IReadOnlyList<WidgetInheritItem> Items { get; init; } = [];
}
