using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.ContentTypes;

public sealed class ContentOverviewService : IContentOverviewService
{
    // Items with several variants (culture/segment) have one current draft each, so the recent query reads a few
    // more rows than it returns and keeps the newest per item.
    private const int VariantOverFetch = 4;

    private readonly CmsDbContext _context;
    private readonly IContentPermissionFilters? _filters;

    /// <param name="filters">Counts and lists only the items the user may view; none (unit tests) counts everything.</param>
    public ContentOverviewService(CmsDbContext context, IContentPermissionFilters? filters = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _filters = filters;
    }

    /// <summary>The current drafts the user may view (<paramref name="drafts"/> narrowed when reads are filtered).</summary>
    private async Task<IQueryable<ContentVersion>> VisibleAsync(
        IQueryable<ContentVersion> drafts, IReadOnlyCollection<string>? contentTypes, CancellationToken ct)
    {
        if (_filters == null)
            return drafts;
        var types = contentTypes ?? await _context.Set<ContentNode>().AsNoTracking().Select(n => n.ContentTypeKey).Distinct().ToListAsync(ct);
        return await _filters.ReadPredicateAsync(types, ct) is { } visible ? drafts.Where(visible) : drafts;
    }

    public async Task<IReadOnlyDictionary<string, ContentTypeCounts>> GetCountsByTypeAsync(CancellationToken ct = default)
    {
        // The default variant counts an item once: a translation is the same item, not another one, and its own state
        // (a draft-only translation of a live page) would otherwise read as the item's.
        var versions = _context.Set<ContentVersion>()
            .Where(v => v.Culture == string.Empty && v.Segment == string.Empty);
        var visible = await VisibleAsync(versions.Where(v => v.IsCurrentDraft), null, ct);
        var rows = await _context.Set<ContentNode>()
            .AsNoTracking()
            .Where(n => !n.IsDeleted && visible.Any(v => v.NodeId == n.Id))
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
        var visibleOwn = await VisibleAsync(own.Where(v => v.IsCurrentDraft), null, ct);
        var visibleDefault = await VisibleAsync(_context.Set<ContentVersion>()
            .Where(v => v.IsCurrentDraft && v.Culture == string.Empty && v.Segment == string.Empty), null, ct);
        var rows = await _context.Set<ContentNode>()
            .AsNoTracking()
            .Where(n => !n.IsDeleted
                && (visibleOwn.Any(v => v.NodeId == n.Id) || visibleDefault.Any(v => v.NodeId == n.Id)))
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
        var drafts = await VisibleAsync(versions.Where(v => v.IsCurrentDraft), keys, ct);
        var rows = await drafts
            .AsNoTracking()
            .Where(v => !v.Node.IsDeleted && keys.Contains(v.Node.ContentTypeKey.ToLower()))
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

    public Task<IReadOnlyList<RecentContentItem>> GetRecentlyChangedInVariantAsync(
        ContentVariant variant, IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default)
        // The variant's own current drafts only: in a translation, Recent Changes cover that language's edits.
        => VariantDraftsAsync(variant, contentTypeKeys, take, inReview: false, ct);

    public Task<IReadOnlyList<RecentContentItem>> GetInReviewAsync(
        ContentVariant variant, IReadOnlyCollection<string> contentTypeKeys, int take, CancellationToken ct = default)
        => VariantDraftsAsync(variant, contentTypeKeys, take, inReview: true, ct);

    /// <summary>
    /// The variant's current drafts of the types, newest first, or only those in review, the longest waiting first. Each
    /// node has at most one current draft per variant, so no per-item dedupe is needed.
    /// </summary>
    private async Task<IReadOnlyList<RecentContentItem>> VariantDraftsAsync(
        ContentVariant variant, IReadOnlyCollection<string> contentTypeKeys, int take, bool inReview, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contentTypeKeys);
        if (take <= 0 || contentTypeKeys.Count == 0)
            return [];

        var keys = contentTypeKeys.Select(k => k.ToLowerInvariant()).Distinct().ToList();
        var versions = _context.Set<ContentVersion>();
        var drafts = (await VisibleAsync(versions.Where(v => v.IsCurrentDraft), keys, ct))
            .AsNoTracking()
            .Where(v => v.Culture == variant.Culture && v.Segment == variant.Segment
                && !v.Node.IsDeleted && keys.Contains(v.Node.ContentTypeKey.ToLower()));
        var ordered = inReview
            ? drafts.Where(v => v.State == ContentVersionState.InReview).OrderBy(v => v.CreatedUtc)
            : drafts.OrderByDescending(v => v.CreatedUtc);
        return await ordered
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
