using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace WebWayCMS.Admin.RecycleBin;

/// <summary>Configuration for the Recycle Bin widget: the deleted items of the site, a page at a time.</summary>
public class RecycleBinWidgetConfiguration : WidgetConfiguration
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 200;

    [FormProperty(
        Label = "Page Size",
        HelpText = "Entries per page (1-200). Leave empty for 25.",
        EditorType = EditorType.Number,
        Min = 1,
        Max = MaxPageSize,
        DisplayModes = WidgetDisplayMode.List,
        Order = 1,
        FormComponent = "Number"
    )]
    public int? PageSize { get; set; }

    /// <summary>The configured page size, defaulted and clamped.</summary>
    public int EffectivePageSize => Math.Clamp(PageSize is > 0 ? PageSize.Value : DefaultPageSize, 1, MaxPageSize);
}
