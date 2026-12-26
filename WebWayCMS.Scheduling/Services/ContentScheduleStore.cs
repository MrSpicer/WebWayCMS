using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Scheduling;

/// <summary>The EF <see cref="IContentScheduleStore"/> (portable LINQ; reads are site-filtered like every other).</summary>
public sealed class ContentScheduleStore : IContentScheduleStore, ITenantScheduleStore
{
    private readonly CmsDbContext _context;

    public ContentScheduleStore(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    private IQueryable<ContentVersion> Versions => _context.Set<ContentVersion>().AsNoTracking();

    public async Task<IReadOnlyList<ScheduledAction>> FindDueAsync(DateTime nowUtc, int take, CancellationToken ct = default)
        => await FindDueAsync(Versions.Where(v => v.Node.SiteId != null), nowUtc, take, ct);

    public async Task<IReadOnlyList<ScheduledAction>> FindDueTenantAsync(DateTime nowUtc, int take, CancellationToken ct = default)
        => await FindDueAsync(Versions.IgnoreQueryFilters([Data.DbContexts.CmsQueryFilters.Site]).Where(v => v.Node.SiteId == null), nowUtc, take, ct);

    private static async Task<IReadOnlyList<ScheduledAction>> FindDueAsync(
        IQueryable<ContentVersion> versions, DateTime nowUtc, int take, CancellationToken ct)
    {
        if (take <= 0)
            return [];

        var ends = await versions.DueEnds(nowUtc)
            .OrderBy(v => v.PublishEndUtc)
            .Take(take)
            .Select(v => new ScheduledAction(ScheduledActionKind.Unpublish, v.NodeId, v.Node.ContentTypeKey, v.Id, v.PublishEndUtc!.Value, v.Culture, v.Segment))
            .ToListAsync(ct);
        if (ends.Count >= take)
            return ends;

        var starts = await versions.DueStarts(nowUtc)
            .OrderBy(v => v.PublishStartUtc)
            .Take(take - ends.Count)
            .Select(v => new ScheduledAction(ScheduledActionKind.Publish, v.NodeId, v.Node.ContentTypeKey, v.Id, v.PublishStartUtc!.Value, v.Culture, v.Segment))
            .ToListAsync(ct);

        return [.. ends, .. starts];
    }

    public async Task<Guid?> FindSchedulerUserIdAsync(ScheduledAction action, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        var scheduled = await Versions.FirstOrDefaultAsync(v => v.Id == action.VersionId, ct);
        if (scheduled == null)
            return null;

        var history = await Versions.InVariant(new ContentVariant(scheduled.Culture, scheduled.Segment))
            .Where(v => v.NodeId == scheduled.NodeId && v.VersionNumber <= scheduled.VersionNumber)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new { v.CreatedBy, v.PublishStartUtc, v.PublishEndUtc })
            .ToListAsync(ct);

        var publish = action.Kind == ScheduledActionKind.Publish;
        var date = publish ? scheduled.PublishStartUtc : scheduled.PublishEndUtc;
        var setter = scheduled.CreatedBy;
        foreach (var version in history)
        {
            if ((publish ? version.PublishStartUtc : version.PublishEndUtc) != date)
                break;
            setter = version.CreatedBy;
        }

        return setter;
    }

    public async Task<IReadOnlyDictionary<Guid, ContentSchedule>> GetPendingAsync(
        DateTime nowUtc, ContentVariant variant, CancellationToken ct = default)
    {
        var starts = await Versions.PendingStarts(nowUtc).InVariant(variant)
            .Select(v => new { v.NodeId, v.PublishStartUtc })
            .ToListAsync(ct);
        var ends = await Versions.PendingEnds(nowUtc).InVariant(variant)
            .Select(v => new { v.NodeId, v.PublishEndUtc })
            .ToListAsync(ct);

        var pending = new Dictionary<Guid, ContentSchedule>();
        foreach (var start in starts)
            pending[start.NodeId] = new ContentSchedule(start.PublishStartUtc, null);
        foreach (var end in ends)
            pending[end.NodeId] = pending.TryGetValue(end.NodeId, out var schedule)
                ? schedule with { UnpublishUtc = end.PublishEndUtc }
                : new ContentSchedule(null, end.PublishEndUtc);
        return pending;
    }
}
