using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

using WebWayCMS.Forms;

namespace WebWayCMS.ContentZones;

/// <summary>
/// The JSON form of a widget configuration's inherit bindings. A bound relation field is stored as a sibling
/// key <c>"{Field}@inherit": { "type": "faqs", "relation": "FaqTopicId" }</c> (<c>relation</c> null or absent =
/// the subject itself; an optional <c>item</c> picks one of the targets for a single-valued field) inside the item's <c>ComponentPropertiesJson</c>. Configuration deserialization ignores
/// the key (it names no property), and relation extraction leaves it in place.
/// </summary>
public static class InheritBindingJson
{
    /// <summary>The suffix that marks a binding key.</summary>
    public const string KeySuffix = "@inherit";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>The binding key for the field stored as <paramref name="jsonName"/>.</summary>
    public static string KeyFor(string jsonName) => jsonName + KeySuffix;

    /// <summary>Whether <paramref name="key"/> is a binding key; <paramref name="fieldName"/> is the field it binds.</summary>
    public static bool IsBindingKey(string key, out string fieldName)
    {
        var isBinding = key.Length > KeySuffix.Length && key.EndsWith(KeySuffix, StringComparison.OrdinalIgnoreCase);
        fieldName = isBinding ? key[..^KeySuffix.Length] : string.Empty;
        return isBinding;
    }

    /// <summary>
    /// Reads a binding value: an object with a non-empty string <c>type</c>, an optional string (or null)
    /// <c>relation</c> and an optional Guid string (or null) <c>item</c>. Anything else (null included) is not a binding.
    /// </summary>
    public static bool TryParse(JsonNode? value, out InheritBinding? binding)
    {
        binding = null;
        if (value is not JsonObject obj)
            return false;

        var type = Property(obj, "type");
        if (type is not JsonValue typeValue || !typeValue.TryGetValue<string>(out var typeKey) || string.IsNullOrWhiteSpace(typeKey))
            return false;

        var relation = Property(obj, "relation");
        string? relationName = null;
        if (relation != null)
        {
            if (relation is not JsonValue relationValue || !relationValue.TryGetValue<string>(out var name))
                return false;
            relationName = string.IsNullOrWhiteSpace(name) ? null : name;
        }

        var item = Property(obj, "item");
        Guid? itemId = null;
        if (item != null)
        {
            if (item is not JsonValue itemValue || !itemValue.TryGetValue<string>(out var text) || !Guid.TryParse(text, out var parsed))
                return false;
            itemId = parsed == Guid.Empty ? null : parsed;
        }

        binding = new InheritBinding(typeKey.Trim(), relationName, itemId);
        return true;
    }

    /// <summary>
    /// The well-formed bindings in <paramref name="json"/>, keyed by the bound field's JSON name
    /// (case-insensitive). Malformed bindings and unreadable JSON read as none.
    /// </summary>
    public static IReadOnlyDictionary<string, InheritBinding> Read(string? json)
    {
        var bindings = new Dictionary<string, InheritBinding>(StringComparer.OrdinalIgnoreCase);
        if (ParseObject(json) is not { } root)
            return bindings;

        foreach (var (key, value) in root)
        {
            if (IsBindingKey(key, out var field) && TryParse(value, out var binding))
                bindings[field] = binding!;
        }
        return bindings;
    }

    /// <summary>
    /// <paramref name="json"/> without its null-valued binding keys (a form switched back to "select item").
    /// Returned verbatim when there are none, or when it is not a readable JSON object.
    /// </summary>
    public static string Strip(string? json)
    {
        if (ParseObject(json) is not { } root)
            return json ?? "{}";

        var nulls = root.Where(p => p.Value == null && IsBindingKey(p.Key, out _)).Select(p => p.Key).ToList();
        if (nulls.Count == 0)
            return json!;

        foreach (var key in nulls)
            root.Remove(key);
        return root.ToJsonString(WriteOptions);
    }

    /// <summary>The JSON object in <paramref name="json"/>, or null when it is empty, not an object, or unreadable.</summary>
    public static JsonObject? ParseObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            // Enumerating materializes the object, which is where duplicate keys throw.
            _ = root?.Count;
            return root;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return null;
        }
    }

    private static JsonNode? Property(JsonObject obj, string name)
        => obj.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
}
