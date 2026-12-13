using WebWayCMS.Data.Attributes;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Core.Tests;

public sealed class FixtureInvariantDTO : IVersionedContent
{
    public Guid VersionId { get; set; }
    public ContentVersion Version { get; set; } = new();

    [Invariant]
    public string Code { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;
}
