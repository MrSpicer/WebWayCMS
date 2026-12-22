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
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        var contentType = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => n.Id == nodeId)
            .Select(n => n.ContentTypeKey)
            .FirstOrDefaultAsync(ct);
        if (contentType == null)
            return false;
        var facts = await _ancestry.DescribeAsync(nodeId, ContentVariant.Default, ct);
        var decision = await _permissions.CheckAsync(PermissionSubject.From(user), new PermissionRequest(permission)
        {
            ContentType = contentType,
            NodeId = nodeId,
            Ancestors = facts.Ancestors,
            CreatedBy = facts.CreatedBy,
            State = state ?? facts.State,
        }, ct);
        return decision.Allowed;
    }
}
