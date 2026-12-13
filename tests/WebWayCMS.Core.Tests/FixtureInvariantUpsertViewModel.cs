using WebWayCMS.Attributes;
using WebWayCMS.Data.Attributes;
using WebWayCMS.Models;

namespace WebWayCMS.Core.Tests;

public sealed class FixtureInvariantUpsertViewModel : BaseContentViewModel
{
    [Invariant]
    public string Code { get; init; } = string.Empty;

    [ContentRelation("faqs", Kind = ContentRelationKind.Containment, Required = true, Ordered = true)]
    public Guid ParentId { get; init; }

    [ContentRelation("faqs", Kind = ContentRelationKind.Containment)]
    public IReadOnlyList<Guid> GroupIds { get; init; } = [];

    public string Body { get; init; } = string.Empty;
}
