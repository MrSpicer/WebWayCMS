using Microsoft.Extensions.Options;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Models.Editing;

/// <inheritdoc cref="IEditingAwarenessModel"/>
/// <remarks>
/// A screen's <b>group</b> is its item plus its root: presence on any of them shows, so a page's form, its zone
/// editor and the single-zone editors of its zones see each other. A form follows the changes of its own item; a zone
/// editor follows every change in its root's tree, both in the screen's own variant only. Edits, restores and deletes make a screen stale (reload before
/// saving); publish, unpublish and version deletes are informational.
/// </remarks>
public sealed class EditingAwarenessModel : IEditingAwarenessModel
{
    /// <summary>The longest content type key a heartbeat may name (the presence column's length).</summary>
    public const int MaxContentTypeLength = 64;

    /// <summary>The most item ids one list request may ask about.</summary>
    public const int MaxListNodes = 200;

    /// <summary>The most changes one heartbeat returns (the next one continues from its cursor).</summary>
    public const int MaxChangesPerBeat = 100;

    /// <summary>The name shown for a user that no longer exists.</summary>
    public const string UnknownUserName = "Someone";

    private static readonly HashSet<ContentChangeKind> StaleKinds =
    [
        ContentChangeKind.Created,
        ContentChangeKind.Edited,
        ContentChangeKind.Restored,
        ContentChangeKind.PublishReverted,
        ContentChangeKind.Deleted,
        ContentChangeKind.RestoredFromBin,
        ContentChangeKind.Purged,
        ContentChangeKind.Redacted
    ];

    private readonly IEditorPresenceStore _presence;
    private readonly IContentActivityStore _activity;
    private readonly IContentRootResolver _roots;
    private readonly IUserAdminService _users;
    private readonly EditingAwarenessOptions _options;
    private readonly TimeProvider _time;
    private readonly IContentPermissionFilters? _filters;

    public EditingAwarenessModel(
        IEditorPresenceStore presence,
        IContentActivityStore activity,
        IContentRootResolver roots,
        IUserAdminService users,
        IOptions<EditingAwarenessOptions> options,
        TimeProvider? time = null,
        IContentPermissionFilters? filters = null)
    {
        _filters = filters;
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _activity = activity ?? throw new ArgumentNullException(nameof(activity));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _time = time ?? TimeProvider.System;
    }

    public bool Enabled => _options.Enabled;

    public int HeartbeatSeconds => _options.HeartbeatSeconds;

    /// <summary>Whether a change of <paramref name="kind"/> leaves an editor that shows the item behind.</summary>
    public static bool IsStaleKind(ContentChangeKind kind) => StaleKinds.Contains(kind);

    public async Task<EditingScreen> DescribeScreenAsync(string contentType, Guid nodeId, EditorScreen screen, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        // The cursor first: a change committed while the screen loads is then reported, never skipped.
        var cursor = await _activity.GetCursorAsync(ct);
        Guid? root = screen is EditorScreen.PageZones or EditorScreen.LayoutZones
            ? nodeId
            : (await _roots.GetRootsAsync(contentType, nodeId, ct)).Select(r => (Guid?)r).FirstOrDefault();
        return new EditingScreen(contentType, nodeId, root, screen, cursor);
    }

    public async Task<EditingStatus?> BeatAsync(string userId, EditingBeatRequest request, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsValid())
            throw new ArgumentException("The heartbeat is incomplete.", nameof(request));
        // Only a screen on an item the user may view shows who else is there and what changed.
        if ((await ViewableAsync([request.NodeId], ct)).Count == 0)
            return null;

        var now = _time.GetUtcNow().UtcDateTime;
        var beat = new EditorPresenceBeat(request.SessionId, userId, request.NodeId, request.RootNodeId,
            request.ContentType, request.Screen, now, request.Culture, request.Segment);
        if (!await _presence.BeatAsync(beat, ct))
            return null;

        var group = Group(request.NodeId, request.RootNodeId);
        var others = (await _presence.ListActiveAsync(group, now - _options.PresenceExpiry, ct))
            .Where(p => p.SessionId != request.SessionId)
            .ToList();

        // A form follows its own item; a zone editor its whole tree.
        var followedRoot = request.Screen == EditorScreen.Form ? null : request.RootNodeId;
        var rows = (await _activity.ListSinceAsync(
            request.NodeId, followedRoot, request.Cursor, MaxChangesPerBeat, ct)).ToList();
        var cursor = rows.Count == 0 ? request.Cursor : Math.Max(request.Cursor, rows.Max(r => r.Id));
        // A screen edits one variant: only that variant's changes (and a delete of the whole item) concern it.
        var changes = rows
            .Where(r => r.EditorSessionId != request.SessionId)
            .Where(r => IsWholeItemDelete(r.Action) || SameVariant(r.Culture, r.Segment, request.Culture, request.Segment))
            .ToList();

        var names = await NamesAsync(others.Select(p => p.UserId).Concat(changes.Select(c => c.UserId)), ct);
        var editors = Entries(others, userId, names);
        var changeEntries = changes.Select(c => new EditingChangeEntry(
                c.Id,
                NameFor(names, c.UserId),
                SameUser(c.UserId, userId),
                c.Via.ToString(),
                c.Action.ToString(),
                c.Kind.ToString(),
                c.NodeId,
                c.NodeId == request.NodeId,
                c.OccurredUtc,
                IsStaleKind(c.Kind),
                VariantLabel(c.Culture, c.Segment)))
            .ToList();

        return new EditingStatus(editors, changeEntries, cursor, now);
    }

    public Task LeaveAsync(string userId, Guid sessionId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return _presence.LeaveAsync(sessionId, userId, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<EditingPresenceEntry>>> ListActiveForNodesAsync(
        string userId, IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(nodeIds);
        var asked = nodeIds.Where(id => id != Guid.Empty).Distinct().Take(MaxListNodes).ToList();
        var ids = (await ViewableAsync(asked, ct)).ToHashSet();
        if (ids.Count == 0)
            return new Dictionary<Guid, IReadOnlyList<EditingPresenceEntry>>();

        var active = await _presence.ListActiveAsync(ids, Since(), ct);
        var names = await NamesAsync(active.Select(p => p.UserId), ct);
        return ids
            .Select(id => (Id: id, Rows: active.Where(p => p.NodeId == id || p.RootNodeId == id).ToList()))
            .Where(x => x.Rows.Count > 0)
            .ToDictionary(x => x.Id, x => Entries(x.Rows, userId, names));
    }

    public async Task<IReadOnlyList<EditingSession>> ListActiveAsync(Guid? nodeId, CancellationToken ct = default)
    {
        var rows = await _presence.ListActiveAsync(nodeId is { } id ? [id] : null, Since(), ct);
        var viewable = await ViewableAsync(rows.Select(p => p.NodeId).ToList(), ct);
        var active = rows.Where(p => viewable.Contains(p.NodeId)).ToList();
        var names = await NamesAsync(active.Select(p => p.UserId), ct);
        return active
            .Select(p => new EditingSession(p.UserId, NameFor(names, p.UserId), p.ContentTypeKey, p.NodeId, p.RootNodeId,
                p.Screen.ToString(), p.StartedUtc, p.LastSeenUtc, p.Culture, p.Segment))
            .ToList();
    }

    /// <summary>The items of <paramref name="nodeIds"/> the current user may view; all of them without the filters (unit tests).</summary>
    private async Task<IReadOnlySet<Guid>> ViewableAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct)
        => _filters == null ? nodeIds.ToHashSet() : await _filters.AllowedAsync(ContentPermissions.View, nodeIds, ct);

    private DateTime Since() => _time.GetUtcNow().UtcDateTime - _options.PresenceExpiry;

    private static Guid[] Group(Guid nodeId, Guid? rootNodeId)
        => rootNodeId is { } root && root != nodeId ? [nodeId, root] : [nodeId];

    /// <summary>One entry per user and screen, the earliest start, ordered by it.</summary>
    private static IReadOnlyList<EditingPresenceEntry> Entries(
        IEnumerable<EditorPresenceDTO> rows, string userId, IReadOnlyDictionary<string, string> names)
        => rows
            .GroupBy(p => (User: p.UserId.ToLowerInvariant(), p.Screen, p.Culture, p.Segment))
            .Select(g => new EditingPresenceEntry(
                NameFor(names, g.First().UserId),
                g.Key.Screen.ToString(),
                SameUser(g.First().UserId, userId),
                g.Min(p => p.StartedUtc),
                VariantLabel(g.Key.Culture, g.Key.Segment)))
            .OrderBy(e => e.SinceUtc)
            .ToList();

    private async Task<IReadOnlyDictionary<string, string>> NamesAsync(IEnumerable<string> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return ids.Count == 0
            ? new Dictionary<string, string>()
            : await _users.GetDisplayNamesAsync(ids, ct);
    }

    private static string NameFor(IReadOnlyDictionary<string, string> names, string userId)
        => names.TryGetValue(userId, out var name) ? name : UnknownUserName;

    private static bool SameUser(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool SameVariant(string culture, string segment, string otherCulture, string otherSegment)
        => (culture, segment) == (otherCulture, otherSegment);

    /// <summary>
    /// A whole-item delete removes every variant, so it leaves the item behind on every variant's screen. A
    /// <see cref="ContentLifecycleAction.DeleteVariant"/> removes only its own variant (handled by
    /// <see cref="SameVariant"/>).
    /// </summary>
    private static bool IsWholeItemDelete(ContentLifecycleAction action)
        => action == ContentLifecycleAction.Delete;

    /// <summary>The label shown beside a screen or change ("fr-CA"); empty for the default variant.</summary>
    private static string VariantLabel(string culture, string segment)
        => culture.Length > 0 ? culture : segment;
}
