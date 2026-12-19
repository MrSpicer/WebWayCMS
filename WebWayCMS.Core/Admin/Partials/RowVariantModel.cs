using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Partials;

/// <summary>
/// A list row whose shown draft is a fallback: the item has no version in the selected variant, so the row shows
/// another variant's. The row is dimmed, tagged (the partial <c>_RowVariantTag</c>) and offers Translate; it has
/// no publish toggle or delete. Null when the draft is in the selected variant.
/// </summary>
public sealed class RowVariantModel
{
    /// <summary>Why the row is marked: "Not translated" when it shows the default variant, else "Showing" that culture.</summary>
    public string Label { get; init; } = string.Empty;

    public static RowVariantModel? From(ContentVariant shown, ContentVariant selected)
    {
        if (shown == selected)
            return null;
        return new RowVariantModel
        {
            Label = shown == ContentVariant.Default ? "Not translated" : $"Showing {shown.Culture}",
        };
    }
}
