namespace WebWayCMS.Admin.Partials;

/// <summary>
/// The per-item language status strip (the <c>VariantStatusStrip</c> view component): one entry per enabled
/// culture with its state for this item ("English: Live · Français: Draft · Español: Not translated"), each entry
/// a button that switches the selected culture and stays on the item.
/// </summary>
public sealed class VariantStatusStripModel
{
    public IReadOnlyList<VariantStatusItemModel> Items { get; init; } = [];

    /// <summary>The URL the strip's buttons return to after the switch (the current screen).</summary>
    public string ReturnUrl { get; init; } = string.Empty;
}
