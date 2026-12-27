using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests.ContentOperations;

/// <summary>A type placed under "lists" by two containments, without an expected version.</summary>
public sealed class TwiceContainedForm
{
    [ContentRelation("lists", Kind = ContentRelationKind.Containment)]
    public Guid MainListId { get; set; }

    [ContentRelation("lists", Kind = ContentRelationKind.Containment)]
    public Guid? OtherListId { get; set; }

    public string? Name { get; set; }
}
