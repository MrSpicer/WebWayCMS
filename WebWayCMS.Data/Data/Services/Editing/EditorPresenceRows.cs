using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Editing;

/// <summary>Copies a heartbeat onto a presence row.</summary>
internal static class EditorPresenceRows
{
    /// <summary>Sets the row's item, root, type, screen and last-seen time from <paramref name="beat"/>; returns the row.</summary>
    public static EditorPresenceDTO With(this EditorPresenceDTO row, EditorPresenceBeat beat)
    {
        row.NodeId = beat.NodeId;
        row.RootNodeId = beat.RootNodeId;
        row.ContentTypeKey = beat.ContentTypeKey;
        row.Screen = beat.Screen;
        row.Culture = beat.Culture;
        row.Segment = beat.Segment;
        row.LastSeenUtc = beat.AtUtc;
        return row;
    }
}
