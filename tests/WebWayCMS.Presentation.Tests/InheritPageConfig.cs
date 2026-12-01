using WebWayCMS.Attributes;

namespace WebWayCMS.Presentation.Tests;

/// <summary>A page configuration with a relation (stored as <c>config.FeaturedFaqId</c> on the page's version).</summary>
public sealed class InheritPageConfig
{
    [ContentRelation("faqs")]
    public Guid? FeaturedFaqId { get; set; }
}
