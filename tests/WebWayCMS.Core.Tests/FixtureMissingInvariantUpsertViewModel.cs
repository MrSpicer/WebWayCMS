using WebWayCMS.Data.Attributes;
using WebWayCMS.Models;

namespace WebWayCMS.Core.Tests;

public sealed class FixtureMissingInvariantUpsertViewModel : BaseContentViewModel
{
    [Invariant]
    public string Missing { get; init; } = string.Empty;
}
