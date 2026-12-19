using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Reads and writes the JSON content seed ledger. Rows are plain records (no version history) —
/// they are written by <c>JsonContentSeeder</c> and read back on every boot. One row exists per
/// (site, seed id, culture, segment), so a translation's ledger entry is independent of the default item's. Every
/// call reads and writes the current site's rows only.
/// </summary>
public sealed class ContentSeedRecordService : IContentSeedRecordService
{
    private readonly CmsDbContext _context;

    public ContentSeedRecordService(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    private IQueryable<ContentSeedRecordDTO> Rows()
    {
        var siteId = _context.SiteIdForNewRow();
        return _context.Set<ContentSeedRecordDTO>().Where(r => r.SiteId == siteId);
    }

    public async Task<ContentSeedRecordDTO?> GetAsync(Guid seedId, CancellationToken ct = default)
        => await GetAsync(seedId, string.Empty, string.Empty, ct);

    public async Task<ContentSeedRecordDTO?> GetAsync(
        Guid seedId, string culture, string segment, CancellationToken ct = default)
    {
        return await Rows()
            .FirstOrDefaultAsync(
                r => r.SeedId == seedId && r.Culture == culture && r.Segment == segment, ct);
    }

    public async Task<ContentSeedRecordDTO?> GetAnyAsync(Guid seedId, CancellationToken ct = default)
    {
        // The default row wins; otherwise the first variant row in a stable order. An item that exists only as a
        // translation still maps its seed id to the node it produced.
        return await GetAsync(seedId, ct)
            ?? await Rows()
                .Where(r => r.SeedId == seedId)
                .OrderBy(r => r.Culture)
                .ThenBy(r => r.Segment)
                .FirstOrDefaultAsync(ct);
    }

    public async Task UpsertAsync(ContentSeedRecordDTO record, CancellationToken ct = default)
    {
        if (record == null) throw new ArgumentNullException(nameof(record));

        record.SiteId = _context.SiteIdForNewRow();
        var existing = await Rows()
            .FirstOrDefaultAsync(
                r => r.SeedId == record.SeedId && r.Culture == record.Culture && r.Segment == record.Segment, ct);

        if (existing == null)
        {
            _context.Set<ContentSeedRecordDTO>().Add(record);
        }
        else
        {
            _context.Entry(existing).CurrentValues.SetValues(record);
        }

        await _context.SaveChangesAsync(ct);
    }
}
