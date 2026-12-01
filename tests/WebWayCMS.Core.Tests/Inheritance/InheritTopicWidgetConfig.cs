using System.Text.Json.Serialization;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>A widget configuration with single, many and JSON-renamed relation fields.</summary>
public sealed class InheritTopicWidgetConfig : WidgetConfiguration
{
    [FormProperty(Label = "Topic", IsRequired = true)]
    [ContentRelation("faqtopics", Required = true)]
    public Guid? TopicId { get; set; }

    [ContentRelation("faqtopics")]
    public List<Guid> TopicIds { get; set; } = [];

    [JsonPropertyName("faq")]
    [ContentRelation("faqs")]
    public Guid FaqId { get; set; }

    [ContentRelation("pages")]
    public Guid? PageId { get; set; }

    [FormProperty(Label = "Heading")]
    public string? Heading { get; set; }
}
