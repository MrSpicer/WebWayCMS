using WebWayCMS.Attributes;

namespace WebWayCMS.Core.Tests;

/// <summary>A stand-in page upsert view model with an owned relation, for the seeder's <c>related</c> tests.</summary>
public sealed class SeedFakePageUpsert
{
    public string? Title { get; set; }

    [ContentRelation("routes", Kind = ContentRelationKind.Owned)]
    public List<Guid> RouteIds { get; set; } = [];
}
