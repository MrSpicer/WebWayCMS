using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>A container widget configuration naming its FAQ by the singular type key.</summary>
public sealed class InheritFaqWidgetConfig : WidgetConfiguration
{
    [ContentRelation("faq")]
    public Guid? ContainerFaqId { get; set; }
}
