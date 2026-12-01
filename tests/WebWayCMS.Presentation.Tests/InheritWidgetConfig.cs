using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace WebWayCMS.Presentation.Tests;

/// <summary>A widget configuration with a single and a many relation, for the widget-context tests.</summary>
public sealed class InheritWidgetConfig : WidgetConfiguration
{
    [ContentRelation("faqs")]
    public Guid? FaqId { get; set; }

    [ContentRelation("faqtopics")]
    public List<Guid> TopicIds { get; set; } = [];
}
