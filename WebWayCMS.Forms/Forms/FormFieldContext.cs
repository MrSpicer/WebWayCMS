using WebWayCMS.Attributes;

namespace WebWayCMS.Forms;

/// <summary>
/// The single view model every form component receives. Carries the property metadata,
/// current value, rendering mode, and naming hints.
/// </summary>
public sealed class FormFieldContext
{
    /// <summary>
    /// The form property metadata.
    /// </summary>
    public required FormPropertyInfo Property { get; init; }

    /// <summary>
    /// The current value of the property on the model instance.
    /// </summary>
    public object? Value { get; init; }

    /// <summary>
    /// Write (edit) or Read (display) mode.
    /// </summary>
    public FormFieldMode Mode { get; init; } = FormFieldMode.Write;

    /// <summary>
    /// The render mode this field configures, for ViewPicker fields (e.g. the single-item
    /// <c>view.*</c> picker vs. the <c>list.*</c> picker on a widget config form).
    /// </summary>
    public WidgetRenderMode RenderMode { get; init; } = WidgetRenderMode.View;

    /// <summary>
    /// The widget/component name the form is being rendered for, used by ViewPicker fields that do
    /// not name their component explicitly (they pick up the widget name from the form context).
    /// </summary>
    public string ComponentName { get; init; } = string.Empty;

    /// <summary>
    /// The HTML input name attribute value, e.g. "Title".
    /// Empty when <see cref="JsonBound"/> is true (the field uses <c>data-prop</c> instead).
    /// </summary>
    public string InputName { get; init; } = string.Empty;

    /// <summary>
    /// The HTML element id attribute value, which the field's label and help text name too. On a JSON-bound form it has a
    /// prefix of that form's own, since several can be on one page, beside the item's form.
    /// </summary>
    public string ElementId { get; init; } = string.Empty;

    /// <summary>
    /// When true, the field emits a <c>data-prop</c> attribute and no <c>name</c> attribute,
    /// for use with JSON-serialized configuration sub-forms.
    /// </summary>
    public bool JsonBound { get; init; }

    /// <summary>
    /// The "inherit from parent" choices for a relation field on a widget configuration form: what the
    /// widget's ancestors render (computed by the admin from the item's ancestry). Empty for every other field.
    /// </summary>
    public IReadOnlyList<WidgetInheritOption> InheritOptions { get; init; } = [];

    /// <summary>The field's stored inherit binding (<c>"{Field}@inherit"</c>), or null when it names an item.</summary>
    public InheritBinding? InheritBinding { get; init; }

    /// <summary>
    /// True for a widget being added to a parent's zone: a field with inherit options and nothing stored starts
    /// in inherit mode on the first option (a list field then shows all the related content, a single field the
    /// first related item).
    /// </summary>
    public bool InheritByDefault { get; init; }

    // ─── Convenience properties delegating to Property ──────────────────────

    public string Name => Property.Name;
    public string Label => Property.Label;
    public string HelpText => Property.HelpText;
    public string Placeholder => Property.Placeholder;
    public bool IsRequired => Property.IsRequired;
    public bool IsMultiple => Property.IsMultiple;
    public double? Min => Property.Min;
    public double? Max => Property.Max;
    public int? MaxLength => Property.MaxLength;
    public string Pattern => Property.Pattern;
    public string PatternErrorMessage => Property.PatternErrorMessage;
    public Dictionary<string, string> DropdownOptions => Property.DropdownOptions;
    public string EntityType => Property.EntityType;
    public string ViewComponentName => Property.ViewComponentName;

    /// <summary>
    /// The value formatted as a string using <see cref="FormValueFormatter"/>.
    /// </summary>
    public string StringValue => FormValueFormatter.Format(Value);
}
