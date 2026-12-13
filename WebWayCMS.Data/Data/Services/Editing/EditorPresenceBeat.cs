using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>One heartbeat of an open editor screen.</summary>
/// <param name="SessionId">The editor page's session id.</param>
/// <param name="UserId">The signed-in user.</param>
/// <param name="NodeId">The item the screen edits.</param>
/// <param name="RootNodeId">The page or page layout whose zone tree holds the item, if any.</param>
/// <param name="ContentTypeKey">The item's content type.</param>
/// <param name="Screen">The kind of screen.</param>
/// <param name="AtUtc">When the beat arrived.</param>
public sealed record EditorPresenceBeat(
    Guid SessionId,
    string UserId,
    Guid NodeId,
    Guid? RootNodeId,
    string ContentTypeKey,
    EditorScreen Screen,
    DateTime AtUtc,
    string Culture = "",
    string Segment = "");
