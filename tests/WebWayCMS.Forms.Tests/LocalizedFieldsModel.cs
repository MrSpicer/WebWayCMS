using WebWayCMS.Attributes;

namespace WebWayCMS.Forms.Tests;

/// <summary>A field with every translatable text, an empty-text field and a dropdown.</summary>
public class LocalizedFieldsModel
{
    [FormProperty(Label = "Title", HelpText = "Help", Placeholder = "Type", Group = "Main", Pattern = "x",
        PatternErrorMessage = "Bad")]
    public string Title { get; set; } = string.Empty;

    [FormProperty(EditorType = EditorType.Dropdown, Label = "Mode", DropdownOptions = "a:Alpha,b:Beta")]
    public string Mode { get; set; } = "a";
}
