namespace WebWayCMS.Mcp;

/// <summary>A restored item (as an unpublished draft), and a note such as a slug that was taken and changed.</summary>
public sealed record McpRestoreDeletedResult(Guid NodeId, string? Notice);
