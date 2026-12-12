using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Forms;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.Models.ContentZone;

/// <summary>
/// The write-side check of a widget configuration's inherit bindings (<see cref="InheritBindingJson"/>), run by
/// every zone-item config write before validation and relation extraction. Only the shape is checked, never
/// that an ancestor provides the binding (an item can be moved, and a missing subject renders empty).
/// </summary>
public static class WidgetInheritBindingJson
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Normalizes <paramref name="json"/>'s bindings: a null binding (the form switched back to "select item") is
    /// dropped, a valid one is rewritten as <c>{ "type": key, "relation": name|null[, "item": id] }</c> (an <c>item</c>
    /// is kept only on a single-valued field with a relation) and its field's own id
    /// key is dropped (inherit wins). A binding is refused, with a field-named error, when its field is not a
    /// <c>[ContentRelation]</c> property of the widget's configuration, when it is malformed, when its
    /// <c>type</c> is not a registered content type, when a <c>relation</c> is not one of that type's relations
    /// to the field's target, or when no <c>relation</c> is given and the type is not the field's target.
    /// The type and relation checks need <paramref name="contentTypes"/> and <paramref name="relations"/>; either
    /// null skips its check. Returns the JSON, the errors, and the property names bound to inherit (for the
    /// required-field exemption). JSON that is not a readable object is returned unchanged.
    /// </summary>
    public static async Task<(string Json, IReadOnlyList<string> Errors, IReadOnlyCollection<string> BoundProperties)> NormalizeAsync(
        IWidgetRegistry registry,
        IContentTypeRegistry? contentTypes,
        ContentRelationRegistry? relations,
        string componentName,
        string? json,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (InheritBindingJson.ParseObject(json) is not { } root)
            return (json ?? "{}", [], []);

        var bindingKeys = root.Where(p => InheritBindingJson.IsBindingKey(p.Key, out _)).ToList();
        if (bindingKeys.Count == 0)
            return (json!, [], []);

        var configType = await WidgetConfigurationJson.ResolveConfigurationTypeAsync(registry, componentName, ct);
        var fields = configType == null ? [] : RelationProperties.Describe(configType);
        var errors = new List<string>();
        var bound = new List<string>();

        foreach (var (key, value) in bindingKeys)
        {
            InheritBindingJson.IsBindingKey(key, out var fieldName);
            root.Remove(key);
            if (value == null)
                continue;

            var field = fields.FirstOrDefault(f => string.Equals(JsonNameOf(f.Property), fieldName, StringComparison.OrdinalIgnoreCase));
            if (field == null)
            {
                errors.Add($"{fieldName}: only a content relation field can inherit from its parent.");
                continue;
            }

            var label = Label(field);
            if (!InheritBindingJson.TryParse(value, out var binding))
            {
                errors.Add($"{label}: an inherit binding is {{ \"type\": \"<content type>\", \"relation\": \"<relation>\" or null }}.");
                continue;
            }

            if (Check(binding!, field, label, contentTypes, relations, out var canonicalType) is { } error)
            {
                errors.Add(error);
                continue;
            }

            var jsonName = JsonNameOf(field.Property);
            foreach (var idKey in root.Select(p => p.Key).Where(k => string.Equals(k, jsonName, StringComparison.OrdinalIgnoreCase)).ToList())
                root.Remove(idKey);

            var stored = new JsonObject
            {
                ["type"] = canonicalType,
                ["relation"] = binding!.Relation
            };
            // A picked item only means something for a single-valued field reading a relation's targets.
            if (binding.Item is { } item && binding.Relation != null && !field.IsMany)
                stored["item"] = item.ToString();
            root[InheritBindingJson.KeyFor(jsonName)] = stored;
            bound.Add(field.Name);
        }

        return (root.ToJsonString(WriteOptions), errors, bound);
    }

    /// <summary>
    /// Why <paramref name="binding"/> can't fill <paramref name="field"/>, or null when it can;
    /// <paramref name="canonicalType"/> is its content type's registered key.
    /// </summary>
    private static string? Check(
        InheritBinding binding,
        RelationPropertyInfo field,
        string label,
        IContentTypeRegistry? contentTypes,
        ContentRelationRegistry? relations,
        out string canonicalType)
    {
        var target = field.Attribute.TargetContentType;
        canonicalType = binding.ContentType;
        if (contentTypes != null)
        {
            var descriptor = contentTypes.Get(canonicalType) ?? contentTypes.Get(canonicalType + "s");
            if (descriptor == null)
                return $"{label}: '{canonicalType}' is not a registered content type.";
            canonicalType = descriptor.Key;
        }

        if (binding.Relation == null)
            return WidgetInheritanceResolver.IsSameType(canonicalType, target)
                ? null
                : $"{label}: a '{canonicalType}' item can't fill this field (it takes '{target}'). Name one of its relations instead.";

        if (relations == null)
            return null;

        var declaration = relations.Find(canonicalType, binding.Relation);
        return declaration == null
            || declaration.Name.StartsWith(RelationProperties.ConfigPrefix, StringComparison.Ordinal)
            || !WidgetInheritanceResolver.IsSameType(declaration.Attribute.TargetContentType, target)
                ? $"{label}: '{binding.Relation}' is not a relation of '{canonicalType}' to '{target}'."
                : null;
    }

    private static string Label(RelationPropertyInfo field)
        => field.Property.GetCustomAttribute<FormPropertyAttribute>()?.Label is { Length: > 0 } label
            ? label
            : FormPropertyBuilder.InsertSpaces(field.Name);

    // Matches the deserializer's binding: an explicit [JsonPropertyName] wins over the CLR name.
    private static string JsonNameOf(PropertyInfo prop)
        => prop.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? prop.Name;
}
