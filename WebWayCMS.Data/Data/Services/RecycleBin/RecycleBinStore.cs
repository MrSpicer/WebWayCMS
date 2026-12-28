using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.RecycleBin;

/// <inheritdoc cref="IRecycleBinStore"/>
public sealed class RecycleBinStore : IRecycleBinStore
{
    /// <summary>The longest title an entry keeps (its column's length).</summary>
    public const int TitleMaxLength = 512;

    private readonly CmsDbContext _context;
    private readonly ICMSRouteService _routes;
    private readonly IChangeSetScope _changeSetScope;
    private readonly IContentTypeRegistry _contentTypes;
    private readonly IServiceProvider _services;
    private readonly IContentChangeRecorder? _recorder;

    public RecycleBinStore(
        CmsDbContext context,
        ICMSRouteService routes,
        IChangeSetScope changeSetScope,
        IContentTypeRegistry contentTypes,
        IServiceProvider services,
        IContentChangeRecorder? recorder = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _changeSetScope = changeSetScope ?? throw new ArgumentNullException(nameof(changeSetScope));
        _contentTypes = contentTypes ?? throw new ArgumentNullException(nameof(contentTypes));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _recorder = recorder;
    }

    public const string NotInBinMessage = "That item is not in the recycle bin.";

    public const string RecreatedVariantMessage =
        "This translation was started again after it was deleted: delete the new one first, then restore this one.";

    public static string ItemInBinMessage(string title) => $"'{title}' is in the recycle bin: restore it first.";

    public static string ParentInBinMessage(string title) => $"Its parent '{title}' is in the recycle bin: restore that first.";

    public const string ParentGoneMessage = "Its parent no longer exists: choose where to restore it.";

    public static string NotInstalledMessage(string type) => $"Content of type '{type}' is not installed, so it cannot be restored or deleted for good.";

    public static string SlugTakenNotice(string slug, string newSlug) => $"The slug '{slug}' was taken, so it was restored as '{newSlug}'.";

    public Task<RecycleBinEntryDTO?> GetAsync(Guid entryId, CancellationToken ct = default)
        => _context.Set<RecycleBinEntryDTO>().Include(e => e.Members).FirstOrDefaultAsync(e => e.Id == entryId, ct);

    public async Task<Guid?> GetParentAsync(RecycleBinEntryDTO entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Culture != null)
            return null;
        return await DefaultDraft(entry.NodeId)
            .SelectMany(v => v.Relations)
            .Where(r => r.Kind == RelationKind.Containment)
            .Select(r => (Guid?)r.TargetNodeId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<RecycleBinRestoreResult> RestoreAsync(Guid entryId, RestoredParent? newParent = null, CancellationToken ct = default)
    {
        var entry = await GetAsync(entryId, ct);
        if (entry == null)
            return new RecycleBinRestoreResult(false, NotInBinMessage);
        using var _ = _changeSetScope.Current == Guid.Empty ? _changeSetScope.Begin(ChangeSetKind.Restore, entry.NodeId, null) : null;
        return entry.Culture != null
            ? await RestoreVariantAsync(entry, ct)
            : await RestoreItemAsync(entry, newParent, ct);
    }

    private async Task<RecycleBinRestoreResult> RestoreVariantAsync(RecycleBinEntryDTO entry, CancellationToken ct)
    {
        var node = await _context.Set<ContentNode>().FirstOrDefaultAsync(n => n.Id == entry.NodeId, ct);
        if (node == null)
            return new RecycleBinRestoreResult(false, NotInBinMessage);
        if (node.IsDeleted)
            return new RecycleBinRestoreResult(false, ItemInBinMessage(entry.Title));
        if (Writer(node.ContentTypeKey) is not { } writer)
            return new RecycleBinRestoreResult(false, NotInstalledMessage(node.ContentTypeKey));

        var variant = new ContentVariant(entry.Culture, entry.Segment);
        var versions = await _context.Set<ContentVersion>().InVariant(variant).Where(v => v.NodeId == node.Id).ToListAsync(ct);
        if (versions.Any(v => v.RecycleBinEntryId == null))
            return new RecycleBinRestoreResult(false, RecreatedVariantMessage);
        var source = versions.Where(v => v.RecycleBinEntryId == entry.Id).MaxBy(v => v.VersionNumber);
        if (source == null)
            return new RecycleBinRestoreResult(false, NotInBinMessage);

        var parent = await DefaultDraft(node.Id).SelectMany(v => v.Relations)
            .Where(r => r.Kind == RelationKind.Containment).Select(r => (Guid?)r.TargetNodeId).FirstOrDefaultAsync(ct);
        var slug = await FreeSlugAsync(node, variant, source.Slug, parent, ct);
        await writer.WriteRestoredDraftAsync(new RestoredDraft(source.Id, entry.Id, slug), ct);

        _context.Set<RecycleBinEntryDTO>().Remove(entry);
        await _context.SaveChangesAsync(ct);
        return new RecycleBinRestoreResult(true, Notice: SlugNotice(source.Slug, slug), NodeId: node.Id);
    }

    private async Task<RecycleBinRestoreResult> RestoreItemAsync(RecycleBinEntryDTO entry, RestoredParent? newParent, CancellationToken ct)
    {
        var ids = entry.Members.Select(m => m.NodeId).ToList();
        var nodes = await _context.Set<ContentNode>().Where(n => ids.Contains(n.Id)).ToListAsync(ct);
        if (nodes.FirstOrDefault(n => n.Id == entry.NodeId) is not { } root)
            return new RecycleBinRestoreResult(false, NotInBinMessage);
        var writers = new Dictionary<Guid, IRecycleBinWriter>();
        foreach (var node in nodes)
        {
            if (Writer(node.ContentTypeKey) is not { } writer)
                return new RecycleBinRestoreResult(false, NotInstalledMessage(node.ContentTypeKey));
            writers[node.Id] = writer;
        }

        // Its parent must be back first; one that is gone is replaced by the one the restore names.
        var parentId = await GetParentAsync(entry, ct);
        RestoredParent? moveTo = null;
        if (parentId is { } oldParent)
        {
            var parent = await _context.Set<ContentNode>().FirstOrDefaultAsync(n => n.Id == oldParent, ct);
            if (parent is { IsDeleted: true })
                return new RecycleBinRestoreResult(false, ParentInBinMessage(await TitleOfAsync(oldParent, ct)));
            if (parent == null)
            {
                if (newParent == null)
                    return new RecycleBinRestoreResult(false, ParentGoneMessage, NeedsParent: true);
                moveTo = newParent;
                parentId = newParent.NodeId;
            }
        }

        var notices = new List<string>();
        var drafts = await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => ids.Contains(v.NodeId) && v.IsCurrentDraft && v.RecycleBinEntryId == null)
            .ToListAsync(ct);
        foreach (var draft in drafts)
        {
            string? slug = null;
            if (draft.NodeId == root.Id)
            {
                slug = await FreeSlugAsync(root, new ContentVariant(draft.Culture, draft.Segment), draft.Slug, parentId, ct);
                if (SlugNotice(draft.Slug, slug) is { } notice)
                    notices.Add(notice);
            }
            await writers[draft.NodeId].WriteRestoredDraftAsync(
                new RestoredDraft(draft.Id, entry.Id, slug, draft.NodeId == root.Id ? moveTo : null), ct);
        }

        foreach (var node in nodes)
            node.IsDeleted = false;
        _context.Set<RecycleBinEntryDTO>().Remove(entry);
        await _context.SaveChangesAsync(ct);
        return new RecycleBinRestoreResult(true, Notice: notices.Count == 0 ? null : string.Join(" ", notices), NodeId: root.Id);
    }

    public async Task<RecycleBinPage> ListAsync(RecycleBinListQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var entries = _context.Set<RecycleBinEntryDTO>().AsNoTracking();
        if (!string.IsNullOrEmpty(query.ContentType))
            entries = entries.Where(e => e.ContentTypeKey == query.ContentType);
        if (query.Visible is { } visible)
        {
            var allowed = _context.Set<ContentVersion>()
                .Where(v => v.IsCurrentDraft && v.Culture == string.Empty && v.Segment == string.Empty)
                .Where(visible)
                .Select(v => v.NodeId);
            var createdBy = query.CreatedBy;
            var nodes = _context.Set<ContentNode>();
            // The user's own: they created the translated item, or every content item in the entry (its zones and widgets
            // count as the page's), which is who may purge it without the permission (PermissionLifecycleGuard).
            entries = entries.Where(e => allowed.Contains(e.NodeId)
                || (createdBy != null
                    && nodes.Any(n => n.Id == e.NodeId && n.CreatedBy == createdBy)
                    && (e.Culture != null
                        || !e.Members.Any(m => nodes.Any(n => n.Id == m.NodeId
                            && n.CreatedBy != createdBy
                            && n.ContentTypeKey != "contentzones" && n.ContentTypeKey != "contentzoneitems")))));
        }
        var total = await entries.CountAsync(ct);
        var page = await entries
            .OrderByDescending(e => e.DeletedUtc).ThenBy(e => e.Id)
            .Skip(Math.Max(0, query.Skip)).Take(Math.Max(1, query.Take))
            .Include(e => e.Members)
            .ToListAsync(ct);
        return new RecycleBinPage(page, total);
    }

    public async Task<IReadOnlyList<Guid>> ListIdsAsync(DateTime? deletedBefore = null, CancellationToken ct = default)
        => await _context.Set<RecycleBinEntryDTO>().AsNoTracking()
            .Where(e => deletedBefore == null || e.DeletedUtc < deletedBefore)
            .OrderBy(e => e.DeletedUtc).ThenBy(e => e.Id)
            .Select(e => e.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListContentTypesAsync(CancellationToken ct = default)
        => await _context.Set<RecycleBinEntryDTO>().AsNoTracking()
            .Select(e => e.ContentTypeKey).Distinct().OrderBy(t => t)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<RecycleBinParentOption>> ListParentOptionsAsync(
        IReadOnlyCollection<string> contentTypes, int take, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contentTypes);
        var types = contentTypes.ToList();
        return await _context.Set<ContentVersion>().AsNoTracking()
            .Where(v => v.IsCurrentDraft && v.Culture == string.Empty && v.Segment == string.Empty
                     && !v.Node.IsDeleted && types.Contains(v.Node.ContentTypeKey))
            .OrderBy(v => v.Title).ThenBy(v => v.NodeId)
            .Take(Math.Max(1, take))
            .Select(v => new RecycleBinParentOption(v.NodeId, v.Title, v.Node.ContentTypeKey))
            .ToListAsync(ct);
    }

    public Task<ContentNode?> GetNodeAsync(Guid nodeId, CancellationToken ct = default)
        => _context.Set<ContentNode>().AsNoTracking().FirstOrDefaultAsync(n => n.Id == nodeId, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetMemberTypesAsync(RecycleBinEntryDTO entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var ids = entry.Members.Select(m => m.NodeId).ToList();
        return await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => ids.Contains(n.Id))
            .ToDictionaryAsync(n => n.Id, n => n.ContentTypeKey, ct);
    }

    public const string PurgeFailedMessage = "It could not be deleted for good.";

    public async Task<(bool Success, string? ErrorMessage)> PurgeVariantAsync(RecycleBinEntryDTO entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Writer(entry.ContentTypeKey) is not { } writer)
            return (false, NotInstalledMessage(entry.ContentTypeKey));
        if (!await writer.PurgeVersionsAsync(entry.Id, ct))
            return (false, PurgeFailedMessage);
        await RemoveAsync(entry, ct);
        return (true, null);
    }

    public async Task RemoveAsync(RecycleBinEntryDTO entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (await _context.Set<RecycleBinEntryDTO>().FirstOrDefaultAsync(e => e.Id == entry.Id, ct) is { } row)
        {
            _context.Set<RecycleBinEntryDTO>().Remove(row);
            await _context.SaveChangesAsync(ct);
            if (_recorder != null)
                await _recorder.RecordAsync(new ContentChange(entry.NodeId, entry.ContentTypeKey, Guid.Empty, _changeSetScope.Current,
                    ContentChangeKind.Purged, new ContentVariant(entry.Culture ?? string.Empty, entry.Segment ?? string.Empty)), ct);
        }
    }

    /// <summary>
    /// <paramref name="slug"/> when no other item of the type under the same parent (or at the top level) uses it in the
    /// variant, else null when it is free, else the first free <c>slug-2</c>, <c>slug-3</c>, ….
    /// </summary>
    private async Task<string?> FreeSlugAsync(ContentNode node, ContentVariant variant, string slug, Guid? parentId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(slug))
            return null;
        var siblings = _context.Set<ContentVersion>().InVariant(variant)
            .Where(v => v.NodeId != node.Id
                     && !v.Node.IsDeleted
                     && v.Node.ContentTypeKey == node.ContentTypeKey
                     && v.RecycleBinEntryId == null
                     && (v.IsCurrentDraft || v.State == ContentVersionState.Published));
        siblings = parentId is { } parent
            ? siblings.Where(v => v.Relations.Any(r => r.Kind == RelationKind.Containment && r.TargetNodeId == parent))
            : siblings.Where(v => !v.Relations.Any(r => r.Kind == RelationKind.Containment));
        var taken = await siblings.Where(v => v.Slug == slug || v.Slug.StartsWith(slug + "-"))
            .Select(v => v.Slug).Distinct().ToListAsync(ct);
        if (!taken.Contains(slug))
            return null;
        var n = 2;
        while (taken.Contains($"{slug}-{n}"))
            n++;
        return $"{slug}-{n}";
    }

    private static string? SlugNotice(string slug, string? newSlug)
        => newSlug == null ? null : SlugTakenNotice(slug, newSlug);

    private IRecycleBinWriter? Writer(string contentTypeKey)
        => _contentTypes.Get(contentTypeKey) is { } type
            ? _services.GetService(typeof(IContentStore<>).MakeGenericType(type.ClrType)) as IRecycleBinWriter
            : null;

    private IQueryable<ContentVersion> DefaultDraft(Guid nodeId)
        => _context.Set<ContentVersion>().Where(v => v.NodeId == nodeId && v.IsCurrentDraft && v.Culture == "" && v.Segment == "");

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
