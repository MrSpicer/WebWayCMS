using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Review;

/// <inheritdoc />
public sealed class ContentReviewLookup : IContentReviewLookup
{
    private readonly CmsDbContext _context;
    private readonly IContentVariantScope _variantScope;
    private IReadOnlyDictionary<Guid, ContentVersionState>? _states;

    public ContentReviewLookup(CmsDbContext context, IContentVariantScope? variantScope = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _variantScope = variantScope ?? new ContentVariantScope();
    }

    public async Task<ContentVersionState?> GetAsync(Guid nodeId, CancellationToken ct = default)
    {
        _states ??= await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.IsCurrentDraft && !v.Node.IsDeleted
                        && (v.State == ContentVersionState.InReview || v.State == ContentVersionState.Approved))
            .InVariant(_variantScope.Current)
            .ToDictionaryAsync(v => v.NodeId, v => v.State, ct);
        return _states.TryGetValue(nodeId, out var state) ? state : null;
    }
}
