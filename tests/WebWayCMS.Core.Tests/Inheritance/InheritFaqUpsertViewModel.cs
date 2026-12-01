using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>The upsert model of the test <c>faqs</c> type: a labelled topic relation, an unlabelled FAQ one, and many topics.</summary>
public sealed class InheritFaqUpsertViewModel
{
    [FormProperty(Label = "FAQ Topic")]
    [ContentRelation("faqtopics")]
    public Guid? FaqTopicId { get; set; }

    [ContentRelation("faqs")]
    public Guid? RelatedFaqId { get; set; }

    [FormProperty(Label = "Topics")]
    [ContentRelation("faqtopics")]
    public List<Guid> TopicIds { get; set; } = [];
}
