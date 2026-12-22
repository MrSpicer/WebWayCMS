using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Services.RecycleBin;

/// <inheritdoc cref="IRecycleBinStore"/>
public sealed class RecycleBinStore : IRecycleBinStore
{
    /// <summary>The longest title an entry keeps (its column's length).</summary>
    public const int TitleMaxLength = 512;

    private readonly CmsDbContext _context;
    private readonly ICMSRouteService _routes;
    private readonly IChangeSetScope _changeSetScope;
    private readonly IContentChangeRecorder? _recorder;

    public RecycleBinStore(
        CmsDbContext context,
        ICMSRouteService routes,
        IChangeSetScope changeSetScope,
        IContentChangeRecorder? recorder = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _changeSetScope = changeSetScope ?? throw new ArgumentNullException(nameof(changeSetScope));
        _recorder = recorder;
    }

    public async Task<RecycleBinEntryDTO?> MoveAsync(IReadOnlyList<RecycleBinMember> members, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(members);
        var root = members.FirstOrDefault(m => m.Depth == 0);
        if (root == null)
            return null;

        var ids = members.Select(m => m.NodeId).Distinct().ToList();
        var nodes = await _context.Set<ContentNode>()
            .Where(n => ids.Contains(n.Id) && !n.IsDeleted)
            .ToDictionaryAsync(n => n.Id, ct);
        if (!nodes.TryGetValue(root.NodeId, out var rootNode))
            return null;

        using var _ = _changeSetScope.Current == Guid.Empty ? _changeSetScope.Begin(ChangeSetKind.Delete, root.NodeId, null) : null;

        var entry = new RecycleBinEntryDTO
        {
            Id = Guid.NewGuid(),
            SiteId = rootNode.SiteId,
            NodeId = rootNode.Id,
            ContentTypeKey = rootNode.ContentTypeKey,
            Title = Truncate(await TitleOfAsync(rootNode.Id, ct)),
            DeletedUtc = DateTime.UtcNow,
            DeletedBy = _changeSetScope.CurrentUserId,
        };
        foreach (var member in members.Where(m => nodes.ContainsKey(m.NodeId)).DistinctBy(m => m.NodeId))
        {
            entry.Members.Add(new RecycleBinEntryNodeDTO { EntryId = entry.Id, NodeId = member.NodeId, Depth = member.Depth });
            nodes[member.NodeId].IsDeleted = true;
        }
        _context.Set<RecycleBinEntryDTO>().Add(entry);
        await _context.SaveChangesAsync(ct);

        // A deleted item answers no URL: its pages', widgets' and route items' rows go (a restore brings it back as a
        // draft, and its publish projects them again).
        await _routes.DeleteByNodesAsync(nodes.Keys.ToList(), ct);

        foreach (var node in nodes.Values)
            await RecordAsync(node, ContentChangeKind.Deleted, ct);
        return entry;
    }

    /// <summary>The item's default-variant current draft title, else its newest version's.</summary>
    private async Task<string> TitleOfAsync(Guid nodeId, CancellationToken ct)
    {
        var versions = _context.Set<ContentVersion>().Where(v => v.NodeId == nodeId);
        return await versions
                   .Where(v => v.IsCurrentDraft && v.Culture == "" && v.Segment == "")
                   .Select(v => v.Title)
                   .FirstOrDefaultAsync(ct)
               ?? await versions.OrderByDescending(v => v.CreatedUtc).Select(v => v.Title).FirstOrDefaultAsync(ct)
               ?? string.Empty;
    }

    private static string Truncate(string title)
        => title.Length > TitleMaxLength ? title[..TitleMaxLength] : title;

    private Task RecordAsync(ContentNode node, ContentChangeKind kind, CancellationToken ct)
        => _recorder?.RecordAsync(new ContentChange(node.Id, node.ContentTypeKey, Guid.Empty, _changeSetScope.Current, kind), ct)
           ?? Task.CompletedTask;
}
