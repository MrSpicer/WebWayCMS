using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.ContentTypes;

public sealed class ContentOverviewService : IContentOverviewService
{
    // Items with several variants (culture/segment) have one current draft each, so the recent query reads a few
    // more rows than it returns and keeps the newest per item.
    private const int VariantOverFetch = 4;

    private readonly CmsDbContext _context;

    public ContentOverviewService(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<IReadOnlyDictionary<string, ContentTypeCounts>> GetCountsByTypeAsync(CancellationToken ct = default)
    {
        // The default variant counts an item once: a translation is the same item, not another one, and its own state
        // (a draft-only translation of a live page) would otherwise read as the item's.
        var versions = _context.Set<ContentVersion>()
            .Where(v => v.Culture == string.Empty && v.Segment == string.Empty);
        var rows = await _context.Set<ContentNode>()
            .AsNoTracking()
            .Where(n => !n.IsDeleted && versions.Any(v => v.NodeId == n.Id && v.IsCurrentDraft))
            .Select(n => new
            {
                n.ContentTypeKey,
                Live = versions.Any(v => v.NodeId == n.Id && v.State == ContentVersionState.Published),
                Draft = versions.Any(v => v.NodeId == n.Id && v.IsCurrentDraft && v.State != ContentVersionState.Published),
            })
            .GroupBy(n => n.ContentTypeKey)
            .Select(g => new
            {
                g.Key,
                Total = g.Count(),
                Live = g.Count(n => n.Live),
                Pending = g.Count(n => n.Live && n.Draft),
            })
            .ToListAsync(ct);

        var byKey = new Dictionary<string, ContentTypeCounts>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            // Keys differing only by case are one type to the registry.
            var counts = byKey.GetValueOrDefault(row.Key, ContentTypeCounts.Empty);
            byKey[row.Key] = new ContentTypeCounts(counts.Total + row.Total, counts.Live + row.Live, counts.Pending + row.Pending);
        }
        return byKey;
    }

    public async Task<IReadOnlyList<RecentContentItem>> GetRecentlyChangedAsync(
        IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contentTypeKeys);
        if (take <= 0 || contentTypeKeys.Count == 0)
            return [];

        var keys = contentTypeKeys.Select(k => k.ToLowerInvariant()).Distinct().ToList();
        var versions = _context.Set<ContentVersion>();
        var rows = await versions
            .AsNoTracking()
            .Where(v => v.IsCurrentDraft && !v.Node.IsDeleted && keys.Contains(v.Node.ContentTypeKey.ToLower()))
            .OrderByDescending(v => v.CreatedUtc)
            .ThenBy(v => v.Id)
            .Take(take * VariantOverFetch)
            .Select(v => new RecentContentItem(
                v.NodeId,
                v.Node.ContentTypeKey,
                v.Title,
                v.ChangeNote,
                v.State,
                v.CreatedUtc,
                // Live in the changed version's own variant (a translation's edit reports the translation's state).
                versions.Any(p => p.NodeId == v.NodeId && p.Culture == v.Culture && p.Segment == v.Segment
                               && p.State == ContentVersionState.Published)))
            .ToListAsync(ct);

        return rows.DistinctBy(r => r.NodeId).Take(take).ToList();
    }
}
