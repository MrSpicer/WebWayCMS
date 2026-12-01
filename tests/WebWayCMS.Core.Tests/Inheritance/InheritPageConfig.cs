using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>A page configuration with one relation (a <c>config.*</c> relation on the page's version).</summary>
public sealed class InheritPageConfig
{
    [ContentRelation("faqs")]
    public Guid? FeaturedFaqId { get; set; }
}
