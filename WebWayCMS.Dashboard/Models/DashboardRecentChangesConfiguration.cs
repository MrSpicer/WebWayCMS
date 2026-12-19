using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Forms;

namespace WebWayCMS.Models.Dashboard;

/// <summary>
/// The Recent Changes Dashboard widget's configuration. <see cref="IncludeEveryLanguage"/> chooses whether the
/// list covers every language's changes (each row named with its language and linking there) or only the selected
/// culture's; the default keeps it to the selected culture.
/// </summary>
public sealed class DashboardRecentChangesConfiguration : WidgetConfiguration
{
    [FormProperty(
        Label = "Every language's changes",
        HelpText = "Show every language's recent changes, each row named with its language. Leave off to cover only the selected culture.",
        EditorType = EditorType.Checkbox,
        FormComponent = "Checkbox",
        Order = 1
    )]
    public bool IncludeEveryLanguage { get; set; }
}
