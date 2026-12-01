using WebWayCMS.Attributes;

namespace WebWayCMS.Forms.Tests;

/// <summary>A widget-configuration-like model with one relation field and one plain field.</summary>
public sealed class InheritFieldsModel
{
    [FormProperty(Label = "Topic", Order = 1)]
    [ContentRelation("faqtopics")]
    public Guid? TopicId { get; set; }

    [FormProperty(Label = "Heading", Order = 2)]
    public string? Heading { get; set; }
}
