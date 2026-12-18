using System.Globalization;

using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Models.Shared;

/// <summary>
/// What an admin list row or picker entry says about the variant of the draft it shows, when that is not the
/// selected variant (the draft is the item's fallback). Empty when the draft is in the selected variant.
/// </summary>
public static class VariantRowLabels
{
    private const string NotTranslated = "Not translated";
    private const string Showing = "Showing {0}";

    /// <summary>
    /// The suffix a picker/list title carries for a fallback draft: "Not translated" when it shows the default
    /// variant (the item has no version in the selected one), else "Showing" the culture it came from.
    /// </summary>
    public static string FallbackSuffix(ContentVariant shown, ContentVariant selected)
    {
        if (shown == selected)
            return string.Empty;
        // In the admin's language: these titles reach the picker as JSON, past the views' localizer.
        var text = CmsTextLocalizer.Shared;
        return shown == ContentVariant.Default
            ? " — " + (text.FindName(NotTranslated) ?? NotTranslated)
            : " — " + string.Format(CultureInfo.CurrentCulture, text.FindName(Showing) ?? Showing, shown.Culture);
    }
}
