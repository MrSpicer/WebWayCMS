using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Hosting;

namespace WebWayCMS.Mcp;

/// <summary>
/// Registers the WebWayCMS MCP server and the toolsets every host with it has. Protocol/SDK wiring only; the testable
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
        services.AddSiteOptions<McpOptions>(McpOptions.SectionName);
        var path = configuration.GetSection(McpOptions.SectionName).Get<McpOptions>()?.Path ?? new McpOptions().Path;

        // Per-user personal access tokens. The scheme is named, never a default, so only the /mcp
        // endpoint's policy uses it. AddMcp() serves the RFC 9728 protected resource metadata the
        // challenge points at; it lists no authorization servers, because tokens are issued in the
        // admin (Identity → Manage → API tokens), not through an OAuth flow.
        services.AddMemoryCache();
        services.AddSingleton<McpAuthFailureThrottle>();
        services.AddScoped<IMcpCaller, HttpMcpCaller>();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, McpTokenSiteAuthorizationHandler>();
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

        services.AddMcpToolset<ContentToolset>();
        services.AddMcpToolset<VersionToolset>();
        services.AddMcpToolset<ChildContentToolset>();
        services.AddMcpToolset<RecycleBinToolset>();
        services.AddMcpToolset<SiteToolset>();
        services.AddMcpToolset<TenantToolset>();
        services.AddMcpToolset<SiteGrantToolset>();
        services.AddMcpToolset<SiteSettingsToolset>();

        // The server offers every McpServerTool in DI: the ones above and what other modules add.
        services.AddMcpServer()
            .WithHttpTransport(o =>
            {
                // Matches the SDK 2.x default, pinned so a future default-shift can't move it silently
                // (1.4 defaulted to stateful; 2.0 flipped it). Stateless is the right posture here: the
                // toolsets never make server-to-client requests (no sampling/elicitation/roots), and each
                // tool call resolving from the per-HTTP-request scope keeps DbContext lifetimes short.
                o.SessionMode = HttpServerSessionMode.Stateless;
            })
            .AddAuthorizationFilters()
            // Read-only tools see only what their caller may view.
            .WithRequestFilters(filters => filters.AddCallToolFilter(McpReadToolFilter.Apply));

        return services;
    }
}
