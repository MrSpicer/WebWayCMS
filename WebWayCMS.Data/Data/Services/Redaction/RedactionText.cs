using System.Text;
using System.Text.Json.Nodes;

namespace WebWayCMS.Data.Services.Redaction;

/// <summary>Literal, case-insensitive replacement used by personal-data redaction (never regular expressions).</summary>
public static class RedactionText
{
    /// <summary>Replaces every case-insensitive occurrence of <paramref name="search"/> in <paramref name="value"/>.</summary>
    public static string Replace(string? value, string search, string replacement, ref int count)
    {
        if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(search))
            return value ?? string.Empty;
        var index = 0;
        var found = value.IndexOf(search, StringComparison.OrdinalIgnoreCase);
        if (found < 0)
            return value;
        var builder = new StringBuilder(value.Length);
        while (found >= 0)
        {
            builder.Append(value, index, found - index);
            builder.Append(replacement);
            index = found + search.Length;
            count++;
            found = value.IndexOf(search, index, StringComparison.OrdinalIgnoreCase);
        }
        builder.Append(value, index, value.Length - index);
        return builder.ToString();
    }

    /// <summary>
    /// Replaces matching string values (never object keys) inside a JSON string when it is an object/array; other
    /// strings are replaced as plain text. Invalid JSON is replaced as plain text.
    /// </summary>
    public static string ReplaceJson(string? value, string search, string replacement, ref int count)
    {
        if (string.IsNullOrEmpty(value))
            return value ?? string.Empty;
        var trimmed = value.TrimStart();
        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            try
            {
                var node = JsonNode.Parse(value)!;
                if (ReplaceNode(node, search, replacement, ref count))
                    return node.ToJsonString();
                return value;
            }
            catch (System.Text.Json.JsonException)
            {
                // Not JSON after all: fall through to plain text.
            }
        }
        return Replace(value, search, replacement, ref count);
    }

    private static bool ReplaceNode(JsonNode node, string search, string replacement, ref int count)
    {
        var changed = false;
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (obj[key] is { } child)
                    {
                        if (child is JsonValue value && value.TryGetValue<string>(out var text))
                        {
                            var replaced = Replace(text, search, replacement, ref count);
                            if (!string.Equals(replaced, text, StringComparison.Ordinal))
                            {
                                obj[key] = replaced;
                                changed = true;
                            }
                        }
                        else
                        {
                            changed |= ReplaceNode(child, search, replacement, ref count);
                        }
                    }
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        var replaced = Replace(text, search, replacement, ref count);
                        if (!string.Equals(replaced, text, StringComparison.Ordinal))
                        {
                            array[i] = replaced;
                            changed = true;
                        }
                    }
                    else if (array[i] is { } child)
                    {
                        changed |= ReplaceNode(child, search, replacement, ref count);
                    }
                }
                break;
        }
        return changed;
    }
}
