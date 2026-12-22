using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

using WebWayCMS.Forms;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// A component's settings (a JSON object keyed by property name) read through its settings type: which settings a write
/// changes, and settings kept from or left out of a payload.
/// </summary>
public static class ComponentSettings
{
    /// <summary>A setting of a component: its property, its field name in the rules (camelCase) and its label.</summary>
    public sealed record Setting(string Property, string Field, string Label);

    /// <summary>The settings the rules can name (<see cref="PermissionCatalogue.Fields"/> of <paramref name="settingsType"/>).</summary>
    public static IReadOnlyList<Setting> Of(string componentKey, Type settingsType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(componentKey);
        ArgumentNullException.ThrowIfNull(settingsType);
        return PermissionCatalogue.Fields(componentKey, settingsType)
            .Select(f => (Target: f, Field: f.Key![(componentKey.Length + 1)..]))
            .Select(f => new Setting(
                settingsType.GetProperty(f.Field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!.Name,
                f.Field,
                f.Target.DisplayName))
            .ToList();
    }

    /// <summary>
    /// The settings whose values differ between the two payloads, each read as <paramref name="settingsType"/> reads it (a
    /// missing value is the type's default, names match whatever their case).
    /// </summary>
    public static IReadOnlyList<Setting> Changed(string componentKey, Type settingsType, string? beforeJson, string? afterJson)
    {
        var before = DynamicConfigurationForm.Materialize(settingsType, beforeJson);
        var after = DynamicConfigurationForm.Materialize(settingsType, afterJson);
        return Of(componentKey, settingsType)
            .Where(s => Value(settingsType, before, s.Property) != Value(settingsType, after, s.Property))
            .ToList();
    }

    /// <summary><paramref name="postedJson"/> with the named settings as <paramref name="storedJson"/> holds them (left out when it has none).</summary>
    public static string Keep(string? storedJson, string? postedJson, IReadOnlyCollection<string> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var stored = Parse(storedJson);
        var posted = Parse(postedJson);
        foreach (var property in properties)
        {
            Remove(posted, property);
            if (stored.FirstOrDefault(p => Matches(p.Key, property)) is { Key: not null } kept)
                posted[property] = kept.Value?.DeepClone();
        }
        return posted.ToJsonString();
    }

    /// <summary><paramref name="json"/> without the named settings.</summary>
    public static string Without(string? json, IReadOnlyCollection<string> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var settings = Parse(json);
        foreach (var property in properties)
            Remove(settings, property);
        return settings.ToJsonString();
    }

    private static string Value(Type settingsType, object? instance, string property)
        => JsonSerializer.Serialize(settingsType.GetProperty(property)!.GetValue(instance));

    private static bool Matches(string key, string property) => string.Equals(key, property, StringComparison.OrdinalIgnoreCase);

    private static void Remove(JsonObject settings, string property)
    {
        foreach (var key in settings.Select(p => p.Key).Where(k => Matches(k, property)).ToList())
            settings.Remove(key);
    }

    /// <summary>The payload as an object; anything else (empty, not JSON, not an object) as an empty one.</summary>
    private static JsonObject Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
