namespace WebWayCMS.Controllers.Admin;

/// <summary>The JSON body of <c>POST /wadmin/editing/active</c>: the item ids a list shows.</summary>
public sealed record EditingActiveRequest
{
    public List<Guid> NodeIds { get; init; } = [];
}
