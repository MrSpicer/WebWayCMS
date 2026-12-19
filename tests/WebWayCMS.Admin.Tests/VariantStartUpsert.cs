using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests;

/// <summary>An upsert model for the translation starting-content tests: text, rich text, a shared code, a number.</summary>
public sealed class VariantStartUpsert
{
    public Guid NodeId { get; set; }

    [FormProperty(EditorType = EditorType.Text, FormComponent = "Text", Order = 1)]
    public string Title { get; set; } = "Hello";

    [FormProperty(EditorType = EditorType.RichText, Order = 2)]
    public string Body { get; set; } = "<p>Body</p>";

    [FormProperty(EditorType = EditorType.Text, Order = 3)]
    public string Code { get; set; } = "shared";

    [FormProperty(EditorType = EditorType.Number, Order = 4)]
    public int Count { get; set; } = 3;

    [FormProperty(EditorType = EditorType.Text, FormComponent = "ImagePicker", Order = 5)]
    public string BlobHash { get; set; } = "hash";

    [FormProperty(EditorType = EditorType.Text, Order = 7)]
    public int TextEditedNumber { get; set; } = 7;

    [FormProperty(EditorType = EditorType.Text, Order = 6)]
    public string ReadOnlyText => "computed";
}
