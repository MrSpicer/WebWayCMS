using System.Text.Json.Serialization;

using WebWayCMS.Attributes;

namespace WebWayCMS.Forms;

/// <summary>
/// Contains metadata about a configurable property on a model.
/// Used by the admin UI to generate form fields dynamically.
/// </summary>
public class FormPropertyInfo
{
    /// <summary>
    /// Gets or sets the property name (used as the form field name / JSON key).
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display label for the form field.
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the help text shown below the field.
    /// </summary>
    public string HelpText { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the placeholder text for the input.
    /// </summary>
    public string Placeholder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the type of editor to render.
    /// </summary>
    public EditorType EditorType { get; set; } = EditorType.Text;

    /// <summary>
    /// Gets or sets the CLR type of the property.
    /// </summary>
    [JsonIgnore]
    public Type PropertyType { get; set; } = typeof(string);

    /// <summary>
    /// Gets or sets the display order within the form.
    /// </summary>
    public int Order { get; set; } = 0;

    /// <summary>
    /// Gets or sets the CSS class(es) for the field container.
    /// </summary>
    public string CssClass { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this field groups with the next.
    /// </summary>
    public bool GroupWithNext { get; set; } = false;

    /// <summary>
    /// Gets or sets the group/section name for this property.
    /// </summary>
    public string Group { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this property is required.
    /// </summary>
    public bool IsRequired { get; set; } = false;

    /// <summary>
    /// Gets or sets the entity type for GUID picker fields.
    /// </summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the ViewComponent name for ViewPicker fields.
    /// </summary>
    public string ViewComponentName { get; set; } = string.Empty;

    /// <summary>True when the form's script fills a ViewPicker's options, so it renders even while there are none.</summary>
    public bool OptionsFromScript { get; set; }

    /// <summary>
    /// Gets or sets the view variant this field renders with (empty means the mode's default view).
    /// </summary>
    public string FieldViewName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the render mode this property configures, for ViewPicker fields.
    /// The picker lists only views whose file name starts with this mode's prefix.
    /// </summary>
    public WidgetRenderMode RenderMode { get; set; } = WidgetRenderMode.View;

    /// <summary>
    /// Gets or sets the widget display modes this property applies to (see
    /// <see cref="FormPropertyAttribute.DisplayModes"/>).
    /// </summary>
    public WidgetDisplayMode DisplayModes { get; set; } = WidgetDisplayMode.Single | WidgetDisplayMode.List;

    /// <summary>
    /// True when this property applies to <paramref name="displayMode"/>; a null mode (a form that
    /// is not rendered for a particular display mode) matches every property.
    /// </summary>
    public bool AppliesTo(WidgetDisplayMode? displayMode)
        => displayMode == null || (DisplayModes & displayMode.Value) != 0;

    /// <summary>
    /// Gets or sets dropdown options as key-value pairs.
    /// </summary>
    public Dictionary<string, string> DropdownOptions { get; set; } = new();

    /// <summary>
    /// Gets or sets the minimum value for numeric fields.
    /// </summary>
    public double? Min { get; set; }

    /// <summary>
    /// Gets or sets the maximum value for numeric fields.
    /// </summary>
    public double? Max { get; set; }

    /// <summary>
    /// Gets or sets the maximum length for string fields.
    /// </summary>
    public int? MaxLength { get; set; }

    /// <summary>
    /// Gets or sets the regex pattern for validation.
    /// </summary>
    public string Pattern { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the error message for pattern validation.
    /// </summary>
    public string PatternErrorMessage { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the registered name of the form component to use for this property.
    /// When non-empty, bypasses <see cref="EditorType"/>-based resolution.
    /// </summary>
    public string FormComponent { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether this field holds many values (a many
    /// <see cref="ContentRelationAttribute"/> relation, an <c>IEnumerable&lt;Guid&gt;</c>).
    /// </summary>
    public bool IsMultiple { get; set; }

    /// <summary>
    /// Gets or sets the relation kind when this field is a <see cref="ContentRelationAttribute"/>
    /// relation; null otherwise.
    /// </summary>
    public ContentRelationKind? RelationKind { get; set; }

    /// <summary>
    /// The target type of a relation that may point at a type this host does not install
    /// (<see cref="ContentRelationAttribute.TargetOptional"/>), else null. The form leaves the field out when it is missing.
    /// </summary>
    [JsonIgnore]
    public string? OptionalRelationTarget { get; set; }

    /// <summary>
    /// Gets or sets the default value for this property (as a string for JSON serialization).
    /// </summary>
    public object? DefaultValue { get; set; }
}