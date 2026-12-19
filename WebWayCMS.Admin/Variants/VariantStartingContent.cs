using System.Reflection;

using WebWayCMS.Attributes;
using WebWayCMS.Forms;

namespace WebWayCMS.Admin.Variants;

/// <summary>The "blank slate" a new translation can start from.</summary>
public static class VariantStartingContent
{
    private static readonly EditorType[] TextEditors = [EditorType.Text, EditorType.TextArea, EditorType.RichText];

    // A field may name its control; only the plain text controls hold translatable text (a picker stores an id or hash).
    private static readonly string[] TextComponents = ["Text", "TextArea", "RichText"];

    /// <summary>
    /// Empties <paramref name="viewModel"/>'s translatable text: every writable <see cref="string"/> form field edited
    /// as text, a text area or rich text, except the <paramref name="defaultOwned"/> ones (the default language keeps
    /// those). Everything else — ids, relations, choices, dates, the expected version — stays, so the save still
    /// starts this language's version of the same item.
    /// </summary>
    public static void Blank(object viewModel, IReadOnlyCollection<string> defaultOwned)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(defaultOwned);

        var type = viewModel.GetType();
        foreach (var field in FormPropertyBuilder.BuildPropertyInfos(type))
        {
            if (!TextEditors.Contains(field.EditorType)
                || field.PropertyType != typeof(string)
                || (!string.IsNullOrEmpty(field.FormComponent)
                    && !TextComponents.Contains(field.FormComponent, StringComparer.OrdinalIgnoreCase))
                || defaultOwned.Contains(field.Name, StringComparer.OrdinalIgnoreCase))
                continue;

            var property = type.GetProperty(field.Name, BindingFlags.Public | BindingFlags.Instance)!;
            if (property.CanWrite)
                property.SetValue(viewModel, string.Empty);
        }
    }
}
