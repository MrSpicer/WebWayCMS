using WebWayCMS.Attributes;

namespace WebWayCMS.ContentZones.Tests;

/// <summary>A widget configuration with a required relation field, for the inherit-binding tests.</summary>
public sealed class InheritConfig : WidgetConfiguration
{
    [FormProperty(Label = "FAQ", IsRequired = true)]
    [ContentRelation("faqs")]
    public Guid? FaqId { get; set; }

    [FormProperty(Label = "Code", MaxLength = 2)]
    public string? Code { get; set; }
}
