using System.Text.Json;
using System.Text.Json.Serialization;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// Reads a <see cref="ContentSeedHostname"/> from a string or an object. An unknown kind or property is an error, never
/// <see cref="SiteHostnameKind.Both"/>: a misspelled kind must not open the admin on a public name.
/// </summary>
public sealed class ContentSeedHostnameJsonConverter : JsonConverter<ContentSeedHostname>
{
    public override ContentSeedHostname Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var element = document.RootElement;
        if (element.ValueKind == JsonValueKind.String)
            return new ContentSeedHostname(element.GetString()!);
        if (element.ValueKind != JsonValueKind.Object)
            throw new JsonException("A host name is a string or an object with a 'name' and a 'kind'.");

        var name = string.Empty;
        var kind = SiteHostnameKind.Both;
        foreach (var property in element.EnumerateObject())
        {
            var value = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : string.Empty;
            if (property.Name.Equals("name", StringComparison.OrdinalIgnoreCase))
                name = value;
            else if (!property.Name.Equals("kind", StringComparison.OrdinalIgnoreCase))
                throw new JsonException($"A host name has no '{property.Name}'.");
            else if (Enum.GetNames<SiteHostnameKind>().FirstOrDefault(n => n.Equals(value, StringComparison.OrdinalIgnoreCase)) is { } known)
                kind = Enum.Parse<SiteHostnameKind>(known);
            else
                throw new JsonException($"The host name kind '{property.Value}' is not Public, Admin or Both.");
        }

        return new ContentSeedHostname(name, kind);
    }

    public override void Write(Utf8JsonWriter writer, ContentSeedHostname value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        writer.WriteString("kind", value.Kind.ToString());
        writer.WriteEndObject();
    }
}
