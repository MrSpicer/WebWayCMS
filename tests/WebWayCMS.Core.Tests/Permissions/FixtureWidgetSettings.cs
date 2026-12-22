using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>A widget's settings: three the rules can name, a hidden one and one without a form field.</summary>
public sealed class FixtureWidgetSettings
{
    [FormProperty(Label = "Heading")]
    public string Heading { get; set; } = string.Empty;

    [FormProperty(Label = "Secret")]
    public string Secret { get; set; } = string.Empty;

    [FormProperty(Label = "Count")]
    public int Count { get; set; }

    [FormProperty(EditorType = EditorType.Hidden)]
    public string Internal { get; set; } = string.Empty;

    public string Plain { get; set; } = string.Empty;
}
