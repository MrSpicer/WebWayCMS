using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Mcp;

/// <summary>
/// A read-only tool (<c>ReadOnly = true</c>) lists and counts only the content its caller may view: the call runs inside
/// <see cref="IContentPermissionFilters.Use"/>, the scope the admin opens for its GET requests. Other tools write and see
/// every item.
/// </summary>
public static class McpReadToolFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Apply(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return async (context, ct) =>
        {
            var readOnly = context.MatchedPrimitive is McpServerTool { ProtocolTool.Annotations.ReadOnlyHint: true };
            if (!readOnly || context.Services?.GetService<IContentPermissionFilters>() is not { } filters)
                return await next(context, ct);
            using (filters.Use())
                return await next(context, ct);
        };
    }
}
