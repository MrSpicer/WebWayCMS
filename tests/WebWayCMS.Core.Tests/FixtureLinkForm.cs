using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests;

/// <summary>A form whose only constraints are its fields' formats.</summary>
public sealed class FixtureLinkForm
{
    [FormProperty(Label = "Link", EditorType = EditorType.Url)]
    public string? Link { get; set; }

    [FormProperty(Label = "Contact", EditorType = EditorType.Email)]
    public string? Contact { get; set; }
}
