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
    private readonly IContentVariantScope? _variants;

    public ItemPermissions(CmsDbContext context, IContentAncestry ancestry, IPermissionService permissions, IContentVariantScope? variants = null)
    {
        _variants = variants;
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
        return await RequestAsync(permission, nodeId, state, _variants?.Current ?? ContentVariant.Default, ct);
    }

    private async Task<PermissionRequest?> RequestAsync(
        string permission, Guid nodeId, ContentVersionState? state, ContentVariant variant, CancellationToken ct)
    {
        var contentType = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => n.Id == nodeId)
            .Select(n => n.ContentTypeKey)
            .FirstOrDefaultAsync(ct);
        if (contentType == null)
            return null;
        var facts = await _ancestry.DescribeAsync(nodeId, variant, ct);
        return new PermissionRequest(permission)
        {
            ContentType = contentType,
            NodeId = nodeId,
            Ancestors = facts.Ancestors,
            CreatedBy = facts.CreatedBy,
            State = state ?? facts.State,
            Culture = variant.Culture,
            Segment = variant.Segment,
            ComponentKind = facts.ComponentKind,
            ComponentKey = facts.ComponentKey,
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
            .Select(v => new { v.NodeId, v.State, v.Culture, v.Segment, v.Node.ContentTypeKey })
            .FirstOrDefaultAsync(ct);
        if (version == null
            || await RequestAsync(permission, version.NodeId, version.State, new ContentVariant(version.Culture, version.Segment), ct) is not { } request)
            return false;
        // The version's own component: the item may have had another widget or page type then.
        if ((await ContentComponents.OfVersionsAsync(_context, [(versionId, version.ContentTypeKey)], ct)).TryGetValue(versionId, out var component))
            request = request with { ComponentKind = component.Kind, ComponentKey = component.Key };
        return (await _permissions.CheckAsync(PermissionSubject.From(user), request, ct)).Allowed;
    }

    public async Task<Guid?> NodeOfVersionAsync(Guid versionId, CancellationToken ct = default)
        => await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.Id == versionId)
            .Select(v => (Guid?)v.NodeId)
            .FirstOrDefaultAsync(ct);

    public async Task<ContentVariant?> VariantOfVersionAsync(Guid versionId, CancellationToken ct = default)
        => await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.Id == versionId)
            .Select(v => new { v.Culture, v.Segment })
            .FirstOrDefaultAsync(ct) is { } version
            ? new ContentVariant(version.Culture, version.Segment)
            : null;
}
