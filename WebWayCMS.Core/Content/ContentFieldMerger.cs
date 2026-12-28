using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace WebWayCMS.Content;

/// <summary>
/// Overlays JSON field values onto a strongly-typed upsert view model by serializing the base model
/// to a <see cref="JsonObject"/>, applying the supplied fields, then deserializing back — which
/// handles <c>init</c>-only view-model properties and allows partial updates. Shared by the MCP
/// tools and the JSON content seeder. A field name the model does not have (compared
/// case-insensitively, as deserialization binds) is refused rather than silently dropped.
/// </summary>
public static class ContentFieldMerger
{
    /// <summary>The error for a payload that is not a JSON object.</summary>
    public const string NotAnObjectMessage = "fields must be a JSON object";

    /// <summary>The end of an unknown field's error, naming the MCP tool that lists them; another caller replaces it.</summary>
    public const string FieldsHint = "describe_content_type lists the fields.";

    /// <summary>Web-default (camelCase) options used for the serialize/deserialize round-trip.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        // MCP and seed authors use the enum names describe_content_type / the field schema report;
        // numbers stay accepted for clients that already send them.
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    /// <summary>
    /// Produces a new instance of <paramref name="baseModel"/>'s type with the supplied
    /// <paramref name="fields"/> overlaid on top. Fails with <see cref="NotAnObjectMessage"/> when the
    /// payload is not a JSON object (including a string that does not decode to an object), and with
    /// an "Unknown field" message when it names a field the model does not have.
    /// </summary>
    public static (object? Model, string? ErrorMessage) TryMerge(object baseModel, JsonElement fields)
        => TryGetObject(fields) is { } overlay ? TryMerge(baseModel, overlay) : (null, NotAnObjectMessage);

    /// <summary>Overlays the properties of <paramref name="overlay"/> onto <paramref name="baseModel"/>.</summary>
    public static (object? Model, string? ErrorMessage) TryMerge(object baseModel, JsonObject overlay)
    {
        var node = JsonSerializer.SerializeToNode(baseModel, baseModel.GetType(), JsonOptions)!.AsObject();

        // The serializer's own property list (camelCase, [JsonIgnore]/[JsonPropertyName] honoured) is exactly what
        // deserialization binds, including properties a conditional ignore leaves out of the serialized node.
        // A model that is not a JSON object contract (e.g. a dictionary) binds any key, so it is not checked.
        var typeInfo = JsonOptions.GetTypeInfo(baseModel.GetType());
        if (typeInfo.Kind == JsonTypeInfoKind.Object)
        {
            // An always-ignored property has neither accessor; a get-only one stays known (as in get_content's output).
            var known = typeInfo.Properties.Where(p => p.Get != null || p.Set != null).Select(p => p.Name).ToList();
            var knownSet = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
            var unknown = overlay.Select(p => p.Key).Where(k => !knownSet.Contains(k)).ToList();
            if (unknown.Count > 0)
                return (null, UnknownFieldsMessage(unknown, known));
        }

        foreach (var prop in overlay)
            node[prop.Key] = prop.Value?.DeepClone();

        return (JsonSerializer.Deserialize(node, baseModel.GetType(), JsonOptions), null);
    }

    /// <summary>
    /// Describes <paramref name="unknown"/> field names, each with the closest of <paramref name="known"/>
    /// as a "did you mean" hint when one is close enough.
    /// </summary>
    internal static string UnknownFieldsMessage(IReadOnlyList<string> unknown, IReadOnlyList<string> known)
    {
        var names = unknown.Select(name => ContentFieldSuggester.Suggest(name, known) is { } hint
            ? $"'{name}' (did you mean '{hint}'?)"
            : $"'{name}'");
        var prefix = unknown.Count == 1 ? "Unknown field" : "Unknown fields:";
        return $"{prefix} {string.Join(", ", names)}. {FieldsHint}";
    }

    /// <summary>
    /// Interprets <paramref name="fields"/> as a JSON object, transparently unwrapping a JSON
    /// object that arrived encoded as a JSON string. Returns <c>null</c> for any other shape.
    /// </summary>
    internal static JsonObject? TryGetObject(JsonElement fields)
    {
        // Most clients send a JSON object, but some encode the object as a JSON string (when the
        // schema leaves the parameter untyped); accept both so a valid write never silently no-ops.
        // Anything else is unusable and must be reported by the caller rather than stored unchanged.
        switch (fields.ValueKind)
        {
            case JsonValueKind.Object:
                return JsonNode.Parse(fields.GetRawText()) as JsonObject;
            case JsonValueKind.String:
                var raw = fields.GetString();
                if (string.IsNullOrWhiteSpace(raw))
                    return null;
                try
                {
                    return JsonNode.Parse(raw) as JsonObject;
                }
                catch (JsonException)
                {
                    return null;
                }
            default:
                return null;
        }
    }
}
