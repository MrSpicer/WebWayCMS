using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Variants;

/// <inheritdoc cref="IContentVariantLookup"/>
public sealed class ContentVariantLookup : IContentVariantLookup
{
    private readonly CmsDbContext _context;

    public ContentVariantLookup(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ContentVariant>>> GetAsync(
        IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        var result = new Dictionary<Guid, IReadOnlyList<ContentVariant>>();
        if (nodeIds.Count == 0)
            return result;

        var rows = await _context.Set<ContentVersion>()
            .AsNoTracking()
            .Where(v => nodeIds.Contains(v.NodeId) && v.RecycleBinEntryId == null && !v.Node.IsDeleted)
            .Select(v => new { v.NodeId, v.Culture, v.Segment })
            .Distinct()
            .ToListAsync(ct);

        foreach (var group in rows.GroupBy(r => r.NodeId))
        {
            result[group.Key] = group
                .Select(r => new ContentVariant(r.Culture, r.Segment))
                .OrderByDescending(v => v == ContentVariant.Default)
                .ThenBy(v => v.Culture, StringComparer.OrdinalIgnoreCase)
                .ThenBy(v => v.Segment, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return result;
    }
}
