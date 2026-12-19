namespace WebWayCMS.Mcp;

/// <summary>One tenant, as reported by <c>list_tenants</c> (the protected connection string is never returned).</summary>
public sealed record McpTenantInfo(Guid Id, string Name, bool IsDefault, string State);
