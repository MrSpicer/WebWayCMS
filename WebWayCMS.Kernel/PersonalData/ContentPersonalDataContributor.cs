using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.PersonalData;

/// <summary>
/// The kernel's personal data contributor: the content items and versions a user created or published, the recycle
/// bin's deleted-by stamps, and the scheduled publishes they set. Content columns keep the bare user id after an erase
/// (they are not personal data in themselves); the scheduled publishes are cancelled and the deleted-by stamps cleared.
/// </summary>
public sealed class ContentPersonalDataContributor : IPersonalDataContributor, IPersonalDataScheduleSource
{
    private readonly CmsDbContext _context;
    private readonly ITenantContext? _tenants;

    public ContentPersonalDataContributor(CmsDbContext context, ITenantContext? tenants = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _tenants = tenants;
    }

    public string SectionName => "Content";

    public PersonalDataStore Store => PersonalDataStore.Tenant;

    public async Task<object?> ExportAsync(string userId, CancellationToken ct = default)
    {
        if (!Guid.TryParse(userId, out var id))
            return null;

        var items = await _context.Set<ContentNode>().AsNoTracking()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(n => n.CreatedBy == id)
            .OrderBy(n => n.CreatedUtc).ThenBy(n => n.Id)
            .Select(n => new
            {
                n.Id,
                n.ContentTypeKey,
                n.SiteId,
                n.CreatedUtc,
                n.IsDeleted,
            })
            .ToListAsync(ct);

        var versions = await _context.Set<ContentVersion>().AsNoTracking()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(v => v.CreatedBy == id || v.PublishedBy == id)
            .OrderBy(v => v.CreatedUtc).ThenBy(v => v.Id)
            .Select(v => new
            {
                v.Id,
                v.NodeId,
                ContentTypeKey = v.Node.ContentTypeKey,
                v.Title,
                v.VersionNumber,
                v.Culture,
                v.Segment,
                v.State,
                v.CreatedBy,
                v.CreatedUtc,
                v.PublishedBy,
                v.PublishedUtc,
                v.ChangeSetId,
                v.IsCurrentDraft,
            })
            .ToListAsync(ct);

        return new { Items = items, Versions = versions, ScheduledPublishes = await ListScheduledPublishesAsync(userId, ct) };
    }

    /// <summary>The sites of the items the user created, wrote a version of, published or deleted.</summary>
    public async Task<IReadOnlyCollection<Guid?>> SitesAsync(string userId, CancellationToken ct = default)
    {
        if (!Guid.TryParse(userId, out var id))
            return [];

        var created = await _context.Set<ContentNode>().AsNoTracking()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(n => n.CreatedBy == id).Select(n => n.SiteId).Distinct().ToListAsync(ct);
        var written = await _context.Set<ContentVersion>().AsNoTracking()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(v => v.CreatedBy == id || v.PublishedBy == id).Select(v => v.Node.SiteId).Distinct().ToListAsync(ct);
        var deleted = await _context.Set<RecycleBinEntryDTO>().AsNoTracking()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(e => e.DeletedBy == id).Select(e => (Guid?)e.SiteId).Distinct().ToListAsync(ct);
        return created.Concat(written).Concat(deleted).ToHashSet();
    }

    public async Task EraseAsync(string userId, CancellationToken ct = default)
    {
        if (!Guid.TryParse(userId, out var id))
            return;

        var changed = false;
        var scheduled = await ScheduledVersionsAsync(ct);
        foreach (var (version, publish) in scheduled)
        {
            if (!await SchedulerIsAsync(version, publish, id, ct))
                continue;
            if (publish)
                version.PublishStartUtc = null;
            else
                version.PublishEndUtc = null;
            changed = true;
        }

        var entries = await _context.Set<RecycleBinEntryDTO>()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(e => e.DeletedBy == id)
            .ToListAsync(ct);
        if (entries.Count > 0)
        {
            foreach (var entry in entries)
                entry.DeletedBy = null;
            changed = true;
        }

        if (changed)
            await _context.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PersonalDataScheduledPublish>> ListScheduledPublishesAsync(
        string userId, CancellationToken ct = default)
    {
        if (!Guid.TryParse(userId, out var id))
            return [];

        var tenantId = _tenants?.TenantId ?? Guid.Empty;
        var result = new List<PersonalDataScheduledPublish>();
        foreach (var (version, publish) in await ScheduledVersionsAsync(ct))
        {
            if (!await SchedulerIsAsync(version, publish, id, ct))
                continue;
            result.Add(new PersonalDataScheduledPublish(
                version.NodeId,
                version.Node.ContentTypeKey,
                version.Title,
                version.Culture,
                version.Segment,
                publish ? "Publish" : "Unpublish",
                (publish ? version.PublishStartUtc : version.PublishEndUtc)!.Value,
                version.Node.SiteId,
                tenantId));
        }
        return result.OrderBy(s => s.DueUtc).ThenBy(s => s.NodeId).ToList();
    }

    /// <summary>Every current publish schedule (start) and live unpublish schedule (end) in the tenant, tracked.</summary>
    private async Task<List<(ContentVersion Version, bool Publish)>> ScheduledVersionsAsync(CancellationToken ct)
    {
        var versions = _context.Set<ContentVersion>()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly);
        var starts = await versions
            .Where(v => v.IsCurrentDraft && !v.Node.IsDeleted
                && (v.State == ContentVersionState.Draft || v.State == ContentVersionState.InReview || v.State == ContentVersionState.Approved)
                && v.PublishedUtc == null
                && v.PublishStartUtc != null
                && v.PublishStartUtc > v.CreatedUtc)
            .ToListAsync(ct);
        var ends = await versions
            .Where(v => v.State == ContentVersionState.Published && !v.Node.IsDeleted
                && v.PublishEndUtc != null
                && (v.PublishedUtc == null || v.PublishEndUtc > v.PublishedUtc))
            .ToListAsync(ct);

        return starts.Select(v => (v, true)).Concat(ends.Select(v => (v, false))).ToList();
    }

    /// <summary>
    /// Whether <paramref name="userId"/> set the schedule: the <c>CreatedBy</c> of the oldest version in the unbroken run
    /// of the item's variants back from the scheduled one that carry the same date (as the scheduler resolves it).
    /// </summary>
    private async Task<bool> SchedulerIsAsync(ContentVersion scheduled, bool publish, Guid userId, CancellationToken ct)
    {
        var history = await _context.Set<ContentVersion>().AsNoTracking()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .Where(v => v.NodeId == scheduled.NodeId && v.Culture == scheduled.Culture && v.Segment == scheduled.Segment
                && v.VersionNumber <= scheduled.VersionNumber)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new { v.CreatedBy, v.PublishStartUtc, v.PublishEndUtc })
            .ToListAsync(ct);

        var date = publish ? scheduled.PublishStartUtc : scheduled.PublishEndUtc;
        var setter = scheduled.CreatedBy;
        foreach (var version in history)
        {
            if ((publish ? version.PublishStartUtc : version.PublishEndUtc) != date)
                break;
            setter = version.CreatedBy;
        }
        return setter == userId;
    }
}
