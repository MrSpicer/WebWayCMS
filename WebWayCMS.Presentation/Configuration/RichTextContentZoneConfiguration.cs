using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace WebWayCMS.ContentZones.Configuration;

/// <summary>
/// Configuration for the Rich Text content-zone widget: one CKEditor field whose HTML is stored inline
/// in the zone item's configuration. Every zone-item write sanitizes it
/// (<c>WidgetConfigurationJson.Sanitize</c>), so the views render it with <c>@Html.Raw</c>.
/// </summary>
public sealed class RichTextContentZoneConfiguration : WidgetConfiguration
{
    /// <remarks>
    /// Not required: a freshly dropped widget starts empty. The whole configuration is capped at the
    /// 4000-character config column, so long or reusable content belongs in a Content Block.
    /// </remarks>
    [FormProperty(
        Label = "Content",
        EditorType = EditorType.RichText,
        FormComponent = "RichText",
        HelpText = "Formatted text shown by this widget (up to about 4000 characters; use a Content Block for longer or reusable content).",
        Order = 1
    )]
    public string? Content { get; set; }
}
