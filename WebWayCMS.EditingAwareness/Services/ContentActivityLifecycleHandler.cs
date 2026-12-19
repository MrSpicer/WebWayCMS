using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>
/// Records every committed content change made by a user into the editors' change feed
/// (<see cref="IContentActivityStore"/>), so an open editor learns that what it shows changed under it. Generic over
/// every content type. Each change gets the roots of its zone tree (<see cref="IContentRootResolver"/>), resolved
/// here rather than taken from the request: a nested write joins the outer action's request, whose
/// <see cref="ContentLifecycleRequest.RootNodeId"/> may be null (the admin item form's zone writes), so the request's
/// root is only the fallback. The system's own writes (the seeder, a zone created on first render) and anonymous
/// writes are not recorded.
/// </summary>
public sealed class ContentActivityLifecycleHandler : IContentLifecycleHandler
{
    private readonly IContentActivityStore _store;
    private readonly IContentRootResolver _roots;
    private readonly IEditorSessionContext _session;

    public ContentActivityLifecycleHandler(IContentActivityStore store, IContentRootResolver roots, IEditorSessionContext session)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    public async Task HandleAsync(ContentLifecycleEvent lifecycleEvent, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lifecycleEvent);
        var request = lifecycleEvent.Request;
        if (request.Actor.IsSystem || request.Actor.UserId is not { } userId)
            return;

        var sessionId = _session.EditorSessionId;
        var via = _session.Via;
        var rows = new List<ContentActivityDTO>();
        foreach (var change in lifecycleEvent.Changes)
        {
            var roots = await _roots.GetRootsAsync(change.ContentTypeKey, change.NodeId, ct);
            IEnumerable<Guid?> targets = roots.Count > 0 ? roots.Select(r => (Guid?)r) : [request.RootNodeId];
            rows.AddRange(targets.Select(root => new ContentActivityDTO
            {
                NodeId = change.NodeId,
                RootNodeId = root,
                ContentTypeKey = change.ContentTypeKey,
                Culture = change.Variant.Culture,
                Segment = change.Variant.Segment,
                Action = request.Action,
                Kind = change.Kind,
                UserId = userId.ToString(),
                EditorSessionId = sessionId,
                Via = via,
                OccurredUtc = lifecycleEvent.OccurredUtc
            }));
        }

        await _store.AppendAsync(rows, ct);
    }
}
