namespace WebWayCMS.Models.Editing;

/// <summary>One open editor screen, as an admin listing (MCP <c>list_active_editors</c>) shows it.</summary>
public sealed record EditingSession(
    string UserId,
    string Name,
    string ContentType,
    Guid NodeId,
    Guid? RootNodeId,
    string Screen,
    DateTime StartedUtc,
    DateTime LastSeenUtc,
    string Culture = "",
    string Segment = "");
