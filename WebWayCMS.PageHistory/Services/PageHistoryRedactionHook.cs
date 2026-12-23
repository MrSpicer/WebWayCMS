using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Redaction;

namespace WebWayCMS.PageHistory;

/// <summary>Keeps page-history notes and state hashes in line when redaction rewrites versions they captured.</summary>
public sealed class PageHistoryRedactionHook : IContentRedactionHook
{
    internal const int NoteMaxLength = 500;

    private readonly CmsDbContext _context;
    private readonly IPageHistoryService _history;

    public PageHistoryRedactionHook(CmsDbContext context, IPageHistoryService history)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _history = history ?? throw new ArgumentNullException(nameof(history));
    }

    public async Task RedactAsync(
        Guid nodeId, IReadOnlyCollection<Guid> versionIds, string searchText, string replacement, CancellationToken ct = default)
    {
        if (versionIds.Count == 0)
            return;
        var snapshotIds = await _context.Set<PageSetSnapshot>()
            .Where(s => s.PageNodeId == nodeId || s.Items.Any(i => versionIds.Contains(i.ItemVersionId)))
            .Select(s => s.Id)
            .ToListAsync(ct);
        foreach (var snapshotId in snapshotIds)
        {
            var state = await _history.GetSnapshotStateAsync(snapshotId, ct);
            var snapshot = await _context.Set<PageSetSnapshot>().Include(s => s.Items).FirstOrDefaultAsync(s => s.Id == snapshotId, ct);
            if (snapshot == null)
                continue;
            if (state != null)
                snapshot.StateHash = PageSetEquality.ContentHash(state.Page, state.Items);
            if (!string.IsNullOrEmpty(snapshot.Note))
            {
                var count = 0;
                var note = RedactionText.Replace(snapshot.Note, searchText, replacement, ref count);
                if (count > 0)
                    snapshot.Note = note.Length <= NoteMaxLength ? note : note[..NoteMaxLength];
            }
        }
    }
}
