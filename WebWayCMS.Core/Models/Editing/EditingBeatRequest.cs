using System.Text.Json.Serialization;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Editing;

/// <summary>An open editor's heartbeat (the JSON body of <c>POST /wadmin/editing/heartbeat</c>).</summary>
public sealed record EditingBeatRequest
{
    /// <summary>The editor page's session id (random per page load).</summary>
    public Guid SessionId { get; init; }

    public string ContentType { get; init; } = string.Empty;

    public Guid NodeId { get; init; }

    public Guid? RootNodeId { get; init; }

    /// <summary>The kind of screen, by name (<c>"PageZones"</c>) or number.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<EditorScreen>))]
    public EditorScreen Screen { get; init; }

    /// <summary>The variant (culture) the screen edits; "" is the default culture.</summary>
    public string Culture { get; init; } = string.Empty;

    /// <summary>The variant (segment) the screen edits; "" is the default segment.</summary>
    public string Segment { get; init; } = string.Empty;

    /// <summary>The last change feed id the screen has seen.</summary>
    public long Cursor { get; init; }

    /// <summary>Whether the request names a session, an item, a content type key that fits, a known screen and a cursor.</summary>
    public bool IsValid() =>
        SessionId != Guid.Empty
        && NodeId != Guid.Empty
        && !string.IsNullOrWhiteSpace(ContentType) && ContentType.Length <= EditingAwarenessModel.MaxContentTypeLength
        && Enum.IsDefined(Screen)
        && Cursor >= 0;
}
