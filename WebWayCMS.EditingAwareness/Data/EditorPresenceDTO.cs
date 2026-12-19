namespace WebWayCMS.Data.Models;

/// <summary>
/// One open admin editing screen (table <c>EditorPresence</c>): the editor page's heartbeat, keyed by the page
/// load's editor session id. Advisory only (it never blocks a write), not content, not versioned and never a
/// public change. Rows past their expiry are ignored on read and pruned in the background.
/// </summary>
public record EditorPresenceDTO
{
    /// <summary>The editor page's session id: a random id per page load, sent with every heartbeat.</summary>
    public Guid SessionId { get; set; }

    /// <summary>The signed-in user (Identity user id).</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The item the screen edits (the page or layout of a zone editor, the zone of the single-zone editor).</summary>
    public Guid NodeId { get; set; }

    /// <summary>The page or page layout whose zone tree holds the item; null when it belongs to none.</summary>
    public Guid? RootNodeId { get; set; }

    /// <summary>The edited item's content type.</summary>
    public string ContentTypeKey { get; set; } = string.Empty;

    /// <summary>The variant (culture) the screen edits; "" is the default culture.</summary>
    public string Culture { get; set; } = string.Empty;

    /// <summary>The variant (segment) the screen edits; "" is the default segment.</summary>
    public string Segment { get; set; } = string.Empty;

    public EditorScreen Screen { get; set; }

    /// <summary>When the screen sent its first heartbeat.</summary>
    public DateTime StartedUtc { get; set; }

    /// <summary>When the screen sent its last heartbeat.</summary>
    public DateTime LastSeenUtc { get; set; }
}
