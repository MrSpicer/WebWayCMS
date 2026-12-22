using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>A form with every kind of property the permission catalogue reads or skips.</summary>
public sealed class PermissionFieldsUpsert
{
    [FormProperty("Title")]
    public string? Title { get; set; }

    [FormProperty]
    public string? BodyText { get; set; }

    [FormProperty("Secret", EditorType.Hidden)]
    public string? Secret { get; set; }

    [ContentRelation("faqs")]
    public Guid? RelatedFaq { get; set; }

    [ContentRelation("faqs")]
    [FormProperty("Picked FAQ")]
    public Guid? PickedFaq { get; set; }

    public string? NotAField { get; set; }
}
