using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Models.Shared;

/// <summary>
/// What an admin list row or picker entry says about the variant of the draft it shows, when that is not the
/// selected variant (the draft is the item's fallback). Empty when the draft is in the selected variant.
/// </summary>
public static class VariantRowLabels
{
    /// <summary>
    /// The suffix a picker/list title carries for a fallback draft: "Not translated" when it shows the default
    /// variant (the item has no version in the selected one), else "Showing" the culture it came from.
    /// </summary>
    public static string FallbackSuffix(ContentVariant shown, ContentVariant selected)
    {
        if (shown == selected)
            return string.Empty;
        return shown == ContentVariant.Default ? " — Not translated" : $" — Showing {shown.Culture}";
    }
}
