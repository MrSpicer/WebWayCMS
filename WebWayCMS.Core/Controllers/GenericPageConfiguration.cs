using WebWayCMS.Security;

namespace WebWayCMS.Controllers;

/// <summary>
/// Configuration model for generic pages: the shared <see cref="PageConfiguration"/> fields.
/// </summary>
public class GenericPageConfiguration : PageConfiguration
{
    /// <summary>
    /// A copy safe to hand to a view that injects <see cref="PageConfiguration.Style"/> and
    /// <see cref="PageConfiguration.Meta"/> into the page head with <c>@Html.Raw</c> (the generic admin page does;
    /// public pages get them from <c>&lt;cms-page-head&gt;</c>, which sanitizes them itself). They are TextArea fields,
    /// outside the save-time rich-text pipeline, so they are neutralized at render time (which also covers values
    /// stored before this existed).
    /// </summary>
    public GenericPageConfiguration SanitizedForRender() => new()
    {
        Style = HeadMarkupSanitizer.SanitizeCss(Style),
        Meta = HeadMarkupSanitizer.SanitizeMeta(Meta)
    };
}
