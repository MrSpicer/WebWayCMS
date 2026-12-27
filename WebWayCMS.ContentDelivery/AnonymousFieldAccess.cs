using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.ContentDelivery;

/// <summary>
/// Which fields and settings of published items an anonymous visitor may view, asked about the published version. (The admin's
/// <see cref="WebWayCMS.Services.Permissions.IContentFieldAccess"/> asks about the draft, for the user signed in.)
/// </summary>
internal sealed class AnonymousFieldAccess
{
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;

    public AnonymousFieldAccess(IPermissionService permissions, IContentAncestry ancestry)
    {
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
    }

    /// <summary>Reads the rules and the items' parents once; the answer then decides each field of the items.</summary>
    public async Task<Func<PublishedSubject, string, bool>> ForAsync(
        string contentType, IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(nodeIds);
        var evaluator = await _permissions.EvaluatorAsync(PermissionSubject.Anonymous, ct);
        var facts = await _ancestry.DescribeManyAsync(nodeIds, ContentVariant.Default, ct);
        return (item, field) =>
        {
            var known = facts.GetValueOrDefault(item.NodeId, ContentItemFacts.None);
            return evaluator.Decide(new PermissionRequest(ContentPermissions.View)
            {
                ContentType = contentType,
                Field = field,
                NodeId = item.NodeId,
                Ancestors = known.Ancestors,
                CreatedBy = known.CreatedBy,
                State = ContentVersionState.Published,
                Culture = item.Culture,
                Segment = item.Segment,
                ComponentKind = item.ComponentKind,
                ComponentKey = item.ComponentKey,
            }).Allowed;
        };
    }
}
