using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.ViewComponents;
using WebWayCMS.Widgets.Configuration;

namespace WebWayCMS.Widgets.ViewComponents;

/// <summary>
/// Renders the formatted text entered directly in the widget's configuration.
/// </summary>
[ContentZoneComponent(
    DisplayName = "Rich Text",
    Description = "Renders formatted text entered in the widget.",
    Category = "Content",
    ConfigurationType = typeof(RichTextContentZoneConfiguration),
    IconClass = "fa-align-left",
    Order = 3
)]
public class RichTextViewComponent : WidgetViewComponent
{
    /// <remarks>
    /// Exactly one parameter, nullable with a default: the zone renderer binds the deserialized
    /// configuration directly only to a single assignable parameter (see <see cref="ImageViewComponent"/>).
    /// </remarks>
    public IViewComponentResult Invoke(RichTextContentZoneConfiguration? config = null)
    {
        if (string.IsNullOrWhiteSpace(config?.Content))
        {
            // Nothing entered yet: the zone editor shows its edit view's "No content" placeholder;
            // public pages render nothing.
            return RenderModeFor(config) == WidgetRenderMode.Edit
                ? ModeView(config, config ?? new RichTextContentZoneConfiguration())
                : Content(string.Empty);
        }

        return ModeView(config, config);
    }
}
