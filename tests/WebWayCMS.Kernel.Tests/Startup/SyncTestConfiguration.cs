using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>A widget configuration whose property definitions the registration sync builds.</summary>
public sealed class SyncTestConfiguration : WidgetConfiguration
{
    [FormProperty(Label = "Heading", EditorType = EditorType.Text, FormComponent = "Text")]
    public string? Heading { get; set; }
}
