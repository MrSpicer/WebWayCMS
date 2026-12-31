using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Accounts.Tokens;
using WebWayCMS.Hosting;

namespace WebWayCMS.Mcp;

/// <summary>The ready-to-paste <c>.mcp.json</c> shown with a new token.</summary>
internal static class McpTokenSetup
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static ApiTokenSetup For(HttpContext http, string token)
    {
        ArgumentNullException.ThrowIfNull(http);
        var path = http.RequestServices.GetRequiredService<IConfiguration>()["Mcp:Path"];
        var url = http.RequestServices.GetRequiredService<IPublicUrlBuilder>().AbsoluteForAdmin(string.IsNullOrEmpty(path) ? new McpOptions().Path : path);
        var config = new Dictionary<string, object>
        {
            ["mcpServers"] = new Dictionary<string, object>
            {
                ["webwaycms"] = new Dictionary<string, object>
                {
                    ["type"] = "http",
                    ["url"] = url,
                    ["headers"] = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" },
                },
            },
        };
        return new ApiTokenSetup("For Claude Code, put this in .mcp.json:", JsonSerializer.Serialize(config, Indented), "Copy .mcp.json");
    }
}
