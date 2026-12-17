using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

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

        return MergeCounts(rows.Select(r => (r.Key, r.Total, r.Live, r.Pending, 0)));
    }

    public async Task<IReadOnlyDictionary<string, ContentTypeCounts>> GetVariantCountsByTypeAsync(
        ContentVariant variant, CancellationToken ct = default)
    {
        if (variant == ContentVariant.Default)
            return await GetCountsByTypeAsync(ct);

        // The variant's own versions decide: an item with a version there counts there, in its own state; an item
        // with none counts as not translated (the default variant's items, the "n not translated" tag).
        var own = _context.Set<ContentVersion>()
            .Where(v => v.Culture == variant.Culture && v.Segment == variant.Segment);
        var rows = await _context.Set<ContentNode>()
            .AsNoTracking()
            .Where(n => !n.IsDeleted
                && (own.Any(v => v.NodeId == n.Id && v.IsCurrentDraft)
                    || _context.Set<ContentVersion>().Any(v =>
                        v.NodeId == n.Id && v.IsCurrentDraft && v.Culture == string.Empty && v.Segment == string.Empty)))
            .Select(n => new
            {
                n.ContentTypeKey,
                Translated = own.Any(v => v.NodeId == n.Id && v.IsCurrentDraft),
                Live = own.Any(v => v.NodeId == n.Id && v.State == ContentVersionState.Published),
                Draft = own.Any(v => v.NodeId == n.Id && v.IsCurrentDraft && v.State != ContentVersionState.Published),
            })
            .GroupBy(n => n.ContentTypeKey)
            .Select(g => new
            {
                g.Key,
                Total = g.Count(n => n.Translated),
                Live = g.Count(n => n.Live),
                Pending = g.Count(n => n.Live && n.Draft),
                NotTranslated = g.Count(n => !n.Translated),
            })
            .ToListAsync(ct);

        return MergeCounts(rows.Select(r => (r.Key, r.Total, r.Live, r.Pending, r.NotTranslated)));
    }

    /// <summary>Merges case-insensitively equal keys into one count (the registry treats them as one type).</summary>
    private static IReadOnlyDictionary<string, ContentTypeCounts> MergeCounts(
        IEnumerable<(string Key, int Total, int Live, int Pending, int NotTranslated)> rows)
    {
        var byKey = new Dictionary<string, ContentTypeCounts>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var counts = byKey.GetValueOrDefault(row.Key, ContentTypeCounts.Empty);
            byKey[row.Key] = new ContentTypeCounts(
                counts.Total + row.Total, counts.Live + row.Live, counts.Pending + row.Pending,
                counts.NotTranslated + row.NotTranslated);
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
                               && p.State == ContentVersionState.Published),
                v.Culture,
                v.Segment))
            .ToListAsync(ct);

        return rows.DistinctBy(r => r.NodeId).Take(take).ToList();
    }

    public async Task<IReadOnlyList<RecentContentItem>> GetRecentlyChangedInVariantAsync(
        ContentVariant variant, IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contentTypeKeys);
        if (take <= 0 || contentTypeKeys.Count == 0)
            return [];

        // The variant's own current drafts only: in a translation, Recent Changes cover that language's edits.
        // Each node has at most one current draft per variant, so no per-item dedupe is needed.
        var keys = contentTypeKeys.Select(k => k.ToLowerInvariant()).Distinct().ToList();
        var versions = _context.Set<ContentVersion>();
        return await versions
            .AsNoTracking()
            .Where(v => v.Culture == variant.Culture && v.Segment == variant.Segment
                && v.IsCurrentDraft && !v.Node.IsDeleted && keys.Contains(v.Node.ContentTypeKey.ToLower()))
            .OrderByDescending(v => v.CreatedUtc)
            .ThenBy(v => v.Id)
            .Take(take)
            .Select(v => new RecentContentItem(
                v.NodeId,
                v.Node.ContentTypeKey,
                v.Title,
                v.ChangeNote,
                v.State,
                v.CreatedUtc,
                versions.Any(p => p.NodeId == v.NodeId && p.Culture == v.Culture && p.Segment == v.Segment
                               && p.State == ContentVersionState.Published),
                v.Culture,
                v.Segment))
            .ToListAsync(ct);
    }
}
