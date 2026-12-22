using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>
/// An item in the recycle bin is kept as it was: no save, publish, version restore or other change reaches it, for any
/// actor, until it is restored. A delete (which finds it already gone), a restore from the bin and a purge (whose own
/// deletes run on it) pass.
/// </summary>
public sealed class RecycleBinLifecycleGuard : IContentLifecycleGuard
{
    public const string InBinMessage = "This item is in the recycle bin: restore it first.";

    private readonly CmsDbContext _context;

    public RecycleBinLifecycleGuard(CmsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<ContentGuardDecision> CheckAsync(ContentLifecycleRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.NodeId is not { } nodeId
            || request.Action is ContentLifecycleAction.Delete or ContentLifecycleAction.RestoreDeleted or ContentLifecycleAction.Purge)
            return ContentGuardDecision.Allow;
        return await _context.Set<ContentNode>().AnyAsync(n => n.Id == nodeId && n.IsDeleted, ct)
            ? ContentGuardDecision.Deny(InBinMessage)
            : ContentGuardDecision.Allow;
    }
}
