using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using ModelContextProtocol.Server;

using WebWayCMS.Hosting;

namespace WebWayCMS.Mcp;

/// <summary>
/// Registers the WebWayCMS MCP server and its toolsets. Protocol/SDK wiring only; the testable
/// logic lives in the toolset classes, so this is validated by running the app.
/// </summary>
[ExcludeFromCodeCoverage]
public static class McpServiceCollectionExtensions
{
    /// <summary>
    /// Adds the MCP server (HTTP transport) and the WebWayCMS toolsets, binding
    /// <see cref="McpOptions"/> from the "Mcp" configuration section.
    /// </summary>
    public static IServiceCollection AddWebWayCmsMcp(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<McpOptions>(configuration.GetSection(McpOptions.SectionName));
        var path = configuration.GetSection(McpOptions.SectionName).Get<McpOptions>()?.Path ?? new McpOptions().Path;

        // Per-user personal access tokens. The scheme is named, never a default, so only the /mcp
        // endpoint's policy uses it. AddMcp() serves the RFC 9728 protected resource metadata the
        // challenge points at; it lists no authorization servers, because tokens are issued in the
        // admin (Identity → Manage → API tokens), not through an OAuth flow.
        services.AddMemoryCache();
        services.AddSingleton<McpAuthFailureThrottle>();
        services.AddScoped<IMcpCaller, HttpMcpCaller>();
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, McpTokenAuthenticationHandler>(McpTokenAuthenticationHandler.SchemeName, null)
            // No display name: Identity lists every scheme that has one as an external login provider, which
            // would put a broken "MCP Authentication" button on the Login and Register pages.
            .AddMcp(McpAuthenticationDefaults.AuthenticationScheme, displayName: null!, o =>
            {
                o.ResourceMetadataUri = new Uri(McpTokenAuthenticationHandler.ResourceMetadataPath, UriKind.Relative);
                o.Events.OnResourceMetadataRequest = ctx =>
                {
                    // The configured public base URL, never the client-chosen Host header.
                    var urls = ctx.HttpContext.RequestServices.GetRequiredService<IPublicUrlBuilder>();
                    ctx.ResourceMetadata = new ProtectedResourceMetadata
                    {
                        Resource = urls.Absolute(path),
                        BearerMethodsSupported = ["header"],
                        ResourceName = "WebWayCMS",
                    };
                    return Task.CompletedTask;
                };
            });

        // Toolsets resolve scoped admin handlers per call.
        services.AddScoped<ContentToolset>();
        services.AddScoped<VersionToolset>();
        services.AddScoped<ChildContentToolset>();
        services.AddScoped<MediaToolset>();
        services.AddScoped<SiteToolset>();
        services.AddScoped<PageHistoryToolset>();
        services.AddScoped<UserToolset>();
        services.AddScoped<LogToolset>();
        services.AddScoped<EditingToolset>();

        // The free-form "fields" parameters are typed as JsonElement, which produces an untyped
        // schema; some clients then send the value as a JSON string. Declaring those parameters as
        // objects in the tool schema makes clients send a real object (McpToolHelpers.Merge tolerates
        // either form regardless).
        var toolOptions = new McpServerToolCreateOptions
        {
            SchemaCreateOptions = new AIJsonSchemaCreateOptions
            {
                TransformSchemaNode = DeclareJsonElementParametersAsObjects,
            },
            // Tool results are EF-backed DTO graphs (e.g. a content zone and its items, whose items
            // reference the zone back). Ignore reference cycles so serializing those results doesn't throw.
            SerializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                ReferenceHandler = ReferenceHandler.IgnoreCycles,
                TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            },
        };

        var tools = ToolsFrom<ContentToolset>(toolOptions)
            .Concat(ToolsFrom<VersionToolset>(toolOptions))
            .Concat(ToolsFrom<ChildContentToolset>(toolOptions))
            .Concat(ToolsFrom<MediaToolset>(toolOptions))
            .Concat(ToolsFrom<SiteToolset>(toolOptions))
            .Concat(ToolsFrom<PageHistoryToolset>(toolOptions))
            .Concat(ToolsFrom<UserToolset>(toolOptions))
            .Concat(ToolsFrom<LogToolset>(toolOptions))
            .Concat(ToolsFrom<EditingToolset>(toolOptions))
            .ToList();

        services.AddMcpServer()
            .WithHttpTransport(o =>
            {
                // Matches the SDK 2.x default, pinned so a future default-shift can't move it silently
                // (1.4 defaulted to stateful; 2.0 flipped it). Stateless is the right posture here: the
                // toolsets never make server-to-client requests (no sampling/elicitation/roots), and each
                // tool call resolving from the per-HTTP-request scope keeps DbContext lifetimes short.
                o.SessionMode = HttpServerSessionMode.Stateless;
            })
            .WithTools(tools)
            .AddAuthorizationFilters();

        return services;
    }

    /// <summary>Builds <see cref="McpServerTool"/>s from a toolset's <c>[McpServerTool]</c> methods,
    /// resolving the toolset from the per-request scoped service provider.</summary>
    private static IEnumerable<McpServerTool> ToolsFrom<T>(McpServerToolCreateOptions options) where T : notnull =>
        typeof(T).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() != null)
            .Select(m => McpServerTool.Create(
                m,
                ctx => ctx.Services!.GetRequiredService<T>(),
                options));

    /// <summary>Gives untyped <see cref="JsonElement"/> parameters (the "fields" payloads) an
    /// explicit object schema so clients send a real JSON object.</summary>
    private static JsonNode DeclareJsonElementParametersAsObjects(AIJsonSchemaCreateContext context, JsonNode node)
    {
        if (context.TypeInfo.Type == typeof(JsonElement) && node is JsonObject obj && !obj.ContainsKey("type"))
            obj["type"] = "object";

        return node;
    }
}