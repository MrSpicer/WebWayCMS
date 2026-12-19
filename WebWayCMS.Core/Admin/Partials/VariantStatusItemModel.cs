namespace WebWayCMS.Admin.Partials;

/// <summary>One culture of the variant status strip: its name, its state for the item, and how to switch to it.</summary>
public sealed class VariantStatusItemModel
{
    /// <summary>The culture's tag, as the switch button posts it.</summary>
    public string Culture { get; init; } = string.Empty;

    /// <summary>The culture's name in itself (English, Français…).</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>The state text: "Live", "Draft", "Live · Draft" or "Not translated".</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>Whether this culture is the selected one.</summary>
    public bool IsCurrent { get; init; }
}
