using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Models;

/// <summary>
/// One committed content change by a user (table <c>ContentActivity</c>), written after the commit by
/// <see cref="Services.Editing.ContentActivityLifecycleHandler"/>. The open editors poll it to learn that what they
/// show changed under them; its <see cref="Id"/> is their cursor. Pruned after the configured retention.
/// </summary>
public record ContentActivityDTO
{
    /// <summary>Ascending id: an editor asks for the rows after the last id it saw.</summary>
    public long Id { get; set; }

    /// <summary>The item written.</summary>
    public Guid NodeId { get; set; }

    /// <summary>The page or page layout whose zone tree holds the item (the item itself for a page or layout); null otherwise.</summary>
    public Guid? RootNodeId { get; set; }

    public string ContentTypeKey { get; set; } = string.Empty;

    /// <summary>The variant (culture) the change was written in; "" is the default culture.</summary>
    public string Culture { get; set; } = string.Empty;

    /// <summary>The variant (segment) the change was written in; "" is the default segment.</summary>
    public string Segment { get; set; } = string.Empty;

    /// <summary>The user action the change belongs to (a page publish's zone items carry <c>Publish</c>).</summary>
    public ContentLifecycleAction Action { get; set; }

    /// <summary>What the write did.</summary>
    public ContentChangeKind Kind { get; set; }

    /// <summary>The user who made the change.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The editor page that made the change (its session id); null for MCP and other callers.</summary>
    public Guid? EditorSessionId { get; set; }

    public ContentActivitySource Via { get; set; }

    public DateTime OccurredUtc { get; set; }
}
