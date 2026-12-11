using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Widgets.Configuration;

/// <summary>
/// Configuration for the Log Viewer widget. <b>List</b> shows the log table (level / time / text filters, paging) and
/// owns the <c>entry/{logId:long}</c> route, where it shows that entry; <b>Single</b> shows only the entry named
/// by its own route.
/// </summary>
public class LogViewerWidgetConfiguration : WidgetConfiguration
{
    [FormProperty(
        Label = "Page Size",
        HelpText = "Entries per page (1-200). Leave empty for 50.",
        EditorType = EditorType.Number,
        Min = 1,
        Max = LogEntryQuery.MaxTake,
        DisplayModes = WidgetDisplayMode.List,
        Order = 1,
        FormComponent = "Number"
    )]
    public int? PageSize { get; set; }

    /// <summary>The configured page size, defaulted and clamped.</summary>
    public int EffectivePageSize => Math.Clamp(PageSize is > 0 ? PageSize.Value : LogEntryQuery.DefaultTake, 1, LogEntryQuery.MaxTake);
}
