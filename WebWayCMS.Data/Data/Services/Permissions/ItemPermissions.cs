using System.Security.Claims;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Permissions;

/// <inheritdoc />
public sealed class ItemPermissions : IItemPermissions
{
    private readonly CmsDbContext _context;
    private readonly IContentAncestry _ancestry;
    private readonly IPermissionService _permissions;

    public ItemPermissions(CmsDbContext context, IContentAncestry ancestry, IPermissionService permissions)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    public async Task<bool> AllowsAsync(
        ClaimsPrincipal? user, string permission, Guid nodeId, ContentVersionState? state = null, CancellationToken ct = default)
    {
        var request = await RequestForAsync(permission, nodeId, state, ct);
        return request != null && (await _permissions.CheckAsync(PermissionSubject.From(user), request, ct)).Allowed;
    }

    public async Task<PermissionRequest?> RequestForAsync(
        string permission, Guid nodeId, ContentVersionState? state = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        var contentType = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => n.Id == nodeId)
            .Select(n => n.ContentTypeKey)
            .FirstOrDefaultAsync(ct);
        if (contentType == null)
            return null;
        var facts = await _ancestry.DescribeAsync(nodeId, ContentVariant.Default, ct);
        return new PermissionRequest(permission)
        {
            ContentType = contentType,
            NodeId = nodeId,
            Ancestors = facts.Ancestors,
            CreatedBy = facts.CreatedBy,
            State = state ?? facts.State,
        };
    }

    public async Task<IReadOnlyDictionary<Guid, ContentItemLabel>> LabelsAsync(
        IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nodeIds);
        if (nodeIds.Count == 0)
            return new Dictionary<Guid, ContentItemLabel>();
        var ids = nodeIds.ToList();
        var nodes = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => ids.Contains(n.Id))
            .Select(n => new { n.Id, n.ContentTypeKey })
            .ToListAsync(ct);
        var titles = await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => ids.Contains(v.NodeId) && v.IsCurrentDraft)
            .Select(v => new { v.NodeId, v.Title, IsDefault = v.Culture == "" && v.Segment == "" })
            .ToListAsync(ct);
        // The default variant's title, else any variant's (an item may exist in one culture only).
        var titleOf = titles.GroupBy(t => t.NodeId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.IsDefault).First().Title);
        return nodes.ToDictionary(n => n.Id,
            n => new ContentItemLabel(n.ContentTypeKey, titleOf.TryGetValue(n.Id, out var title) ? title : string.Empty));
    }

    public async Task<bool> AllowsVersionAsync(ClaimsPrincipal? user, string permission, Guid versionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        var version = await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.Id == versionId)
            .Select(v => new { v.NodeId, v.State })
            .FirstOrDefaultAsync(ct);
        return version != null && await AllowsAsync(user, permission, version.NodeId, version.State, ct);
    }

    public async Task<Guid?> NodeOfVersionAsync(Guid versionId, CancellationToken ct = default)
        => await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.Id == versionId)
            .Select(v => (Guid?)v.NodeId)
            .FirstOrDefaultAsync(ct);
}
