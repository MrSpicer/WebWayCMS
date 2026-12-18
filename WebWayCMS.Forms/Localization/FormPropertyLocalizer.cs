using System.Reflection;

using WebWayCMS.Forms;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// Translates a form field's shown texts (label, help, placeholder, group heading, pattern message and dropdown
/// labels) when the field is rendered. A text is looked up in the resource of the assembly that declares the property,
/// then among every package's names (so a host's field labelled "Title" still gets the shipped translation), and is
/// otherwise left in English. Cached registries and MCP keep the English metadata: only the rendered copy changes.
/// </summary>
public static class FormPropertyLocalizer
{
    /// <summary>Translates <paramref name="properties"/> in place; they must be the caller's own copies
    /// (<see cref="FormPropertyBuilder.BuildPropertyInfos"/> builds new ones on every call).</summary>
    public static void Localize(IEnumerable<FormPropertyInfo> properties, Type modelType, ICmsTextLocalizer text)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(modelType);
        ArgumentNullException.ThrowIfNull(text);

        foreach (var property in properties)
        {
            // A property always has a declaring type; one the model lacks falls back to the model's assembly.
            var member = modelType.GetProperty(property.Name, BindingFlags.Public | BindingFlags.Instance);
            var assembly = member?.DeclaringType!.Assembly ?? modelType.Assembly;
            string Translate(string value) => value.Length == 0
                ? value
                : text.Find(assembly, value) ?? text.FindName(value) ?? value;

            property.Label = Translate(property.Label);
            property.HelpText = Translate(property.HelpText);
            property.Placeholder = Translate(property.Placeholder);
            property.Group = Translate(property.Group);
            property.PatternErrorMessage = Translate(property.PatternErrorMessage);
            if (property.DropdownOptions.Count > 0)
            {
                property.DropdownOptions = property.DropdownOptions.ToDictionary(
                    o => o.Key, o => Translate(o.Value), property.DropdownOptions.Comparer);
            }
        }
    }
}
