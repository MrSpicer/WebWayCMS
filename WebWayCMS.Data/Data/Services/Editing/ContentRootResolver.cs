using Microsoft.EntityFrameworkCore;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>Resolves roots from current drafts through <see cref="PageZoneTree"/>.</summary>
public sealed class ContentRootResolver : IContentRootResolver
{
    private readonly PageZoneTree _tree;

    public ContentRootResolver(PageZoneTree tree)
    {
        _tree = tree ?? throw new ArgumentNullException(nameof(tree));
    }

    public async Task<IReadOnlyList<Guid>> GetRootsAsync(string contentTypeKey, Guid nodeId, CancellationToken ct = default)
    {
        if (string.Equals(contentTypeKey, ZoneRelations.ItemContentType, StringComparison.OrdinalIgnoreCase))
        {
            var zone = await _tree.GetItemZoneAsync(nodeId, ct);
            return zone is { } zoneId && zoneId != Guid.Empty ? await _tree.GetPagesForZoneAsync(zoneId, ct) : [];
        }

        if (string.Equals(contentTypeKey, ContentZoneService.ZoneTypeKey, StringComparison.OrdinalIgnoreCase))
            return await _tree.GetPagesForZoneAsync(nodeId, ct);

        var isRoot = await _tree.Pages().AnyAsync(p => p.Version.NodeId == nodeId, ct)
                     || await _tree.PageLayouts().AnyAsync(p => p.Version.NodeId == nodeId, ct);
        return isRoot ? [nodeId] : [];
    }
}
