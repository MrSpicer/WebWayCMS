namespace WebWayCMS.Mcp;

/// <summary>Result of storing a setting or a set of grants, which have no id or version to answer with.</summary>
public sealed record McpSaveResult(bool Saved);
