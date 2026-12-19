using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.Server;

namespace WebWayCMS.Mcp;

/// <summary>
/// Registers a module's MCP tools. The MCP module serves every registered one; without it they are never asked for.
/// SDK wiring only, so it is validated by running the app.
/// </summary>
[ExcludeFromCodeCoverage]
public static class McpToolsetServiceCollectionExtensions
{
    /// <summary>
    /// Adds <typeparamref name="TToolset"/>'s <c>[McpServerTool]</c> methods. Each call creates the
    /// toolset, with the services it needs from the request. It is not a service itself: on a host without the MCP module
    /// its <see cref="IMcpCaller"/> is missing, and the container would refuse to build.
    /// </summary>
    public static IServiceCollection AddMcpToolset<TToolset>(this IServiceCollection services) where TToolset : class
    {
        ArgumentNullException.ThrowIfNull(services);
        foreach (var method in typeof(TToolset).GetMethods(BindingFlags.Public | BindingFlags.Instance)
                     .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() != null))
            services.AddSingleton(McpServerTool.Create(method, ctx => ActivatorUtilities.CreateInstance<TToolset>(ctx.Services!), Options));
        return services;
    }

    // The free-form "fields" parameters are typed as JsonElement, which produces an untyped
    // schema; some clients then send the value as a JSON string. Declaring those parameters as
    // objects in the tool schema makes clients send a real object (McpToolHelpers.Merge tolerates
    // either form regardless).
    private static readonly McpServerToolCreateOptions Options = new()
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

    /// <summary>Gives untyped <see cref="JsonElement"/> parameters (the "fields" payloads) an
    /// explicit object schema so clients send a real JSON object.</summary>
    private static JsonNode DeclareJsonElementParametersAsObjects(AIJsonSchemaCreateContext context, JsonNode node)
    {
        if (context.TypeInfo.Type == typeof(JsonElement) && node is JsonObject obj && !obj.ContainsKey("type"))
            obj["type"] = "object";

        return node;
    }
}
