using System.Text;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Attributes;
using WebWayCMS.Forms;
using WebWayCMS.Forms.Localization;

namespace WebWayCMS.TagHelpers;

/// <summary>
/// Tag helper that renders Bulma-styled form fields by delegating to view components
/// resolved through <see cref="IFormComponentResolver"/>.
/// </summary>
/// <example>
/// <![CDATA[<form-fields for="@Model" />]]>
/// <![CDATA[<form-fields for="@Model" mode="read" />]]>
/// <![CDATA[<form-fields for="@Model" binding="json" />]]>
/// </example>
[HtmlTargetElement("form-fields", TagStructure = TagStructure.WithoutEndTag)]
public class FormFieldsTagHelper : TagHelper
{
    private readonly IFormComponentResolver _resolver;

    /// <summary>What sets a JSON-bound form's element ids apart from those of the other forms on the page.</summary>
    private readonly string _jsonIdPrefix = $"cfg{Guid.NewGuid():N}_";

    public FormFieldsTagHelper(IFormComponentResolver resolver)
    {
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
    }

    [HtmlAttributeNotBound, ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    /// <summary>
    /// The model instance to generate form fields for.
    /// </summary>
    [HtmlAttributeName("for")]
    public object? For { get; set; }

    /// <summary>
    /// Rendering mode: Write (edit) or Read (display). Default is Write. Together with the request
    /// path (admin vs. public) it selects each field's <see cref="FormFieldRenderMode"/> view.
    /// </summary>
    [HtmlAttributeName("mode")]
    public FormFieldMode Mode { get; set; } = FormFieldMode.Write;

    /// <summary>
    /// Binding mode: Model (name attribute) or Json (data-prop attribute, no name). Default is Model.
    /// </summary>
    [HtmlAttributeName("binding")]
    public FormFieldBinding Binding { get; set; } = FormFieldBinding.Model;

    /// <summary>
    /// The widget/component name this form is rendered for, carried to every field so ViewPicker
    /// fields without an explicit <c>ViewComponentName</c> can discover views for the widget.
    /// Supplied by <c>DynamicConfigurationForm.Render(instance, componentName)</c> via ViewData.
    /// </summary>
    [HtmlAttributeName("component")]
    public string? Component { get; set; }

    /// <summary>
    /// The widget display mode this form is rendered for. When set, only properties whose
    /// <see cref="FormPropertyInfo.DisplayModes"/> include it are rendered. Supplied by
    /// <c>DynamicConfigurationForm.Render(..., displayMode)</c> via ViewData when not set here.
    /// </summary>
    [HtmlAttributeName("display-mode")]
    public WidgetDisplayMode? DisplayMode { get; set; }

    /// <summary>ViewData key: per property name, the "inherit from parent" options of a widget configuration form.</summary>
    public const string InheritOptionsViewDataKey = "DynamicForm:InheritOptions";

    /// <summary>ViewData key: per property name, the inherit bindings stored on a widget configuration.</summary>
    public const string InheritBindingsViewDataKey = "DynamicForm:InheritBindings";

    /// <summary>ViewData key: true when fields with inherit options start in inherit mode (a widget being added).</summary>
    public const string InheritByDefaultViewDataKey = "DynamicForm:InheritByDefault";

    /// <summary>
    /// ViewData key: the property names shown locked (an <see cref="IReadOnlyCollection{T}"/> of names, e.g. the fields
    /// the default language owns while a translation is edited). A locked field keeps its control, so its value still
    /// posts unchanged, inside an <c>inert</c> wrapper nobody can type into, followed by
    /// <see cref="LockedHelpHtmlViewDataKey"/>.
    /// </summary>
    public const string LockedPropertiesViewDataKey = "DynamicForm:LockedProperties";

    /// <summary>ViewData key: trusted HTML shown under every locked field (e.g. an "Edit in the default language" link).</summary>
    public const string LockedHelpHtmlViewDataKey = "DynamicForm:LockedHelpHtml";

    /// <summary>ViewData key: the property names not rendered at all (an <see cref="IReadOnlyCollection{T}"/> of names).</summary>
    public const string ExcludedPropertiesViewDataKey = "DynamicForm:ExcludedProperties";

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = null;

        if (For == null)
            return;

        var modelType = For.GetType();
        var model = For;
        // The display mode and excluded properties travel in ViewData too (set by
        // DynamicConfigurationForm.Render); fields that do not apply are not rendered at all, so
        // the JSON-bound serializer leaves their stored values untouched.
        var displayMode = DisplayMode ?? ViewContext.ViewData["DynamicForm:DisplayMode"] as WidgetDisplayMode?;
        var excluded = ViewContext.ViewData[ExcludedPropertiesViewDataKey] as IReadOnlyCollection<string>
            ?? Array.Empty<string>();
        // Nor is a relation to a type no installed module provides: there is nothing to pick, and the store keeps its value.
        var targets = ViewContext.HttpContext.RequestServices.GetService<IRelationTargets>();
        var properties = FormPropertyBuilder.BuildPropertyInfos(modelType)
            .Where(p => p.AppliesTo(displayMode) && !excluded.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
            .Where(p => p.OptionalRelationTarget == null || targets == null || targets.IsInstalled(p.OptionalRelationTarget))
            .ToList();

        // The component name travels in ViewData (the dynamic form partial is rendered by
        // DynamicConfigurationForm, which has no tag-helper attribute to set it with).
        var componentName = !string.IsNullOrWhiteSpace(Component)
            ? Component!
            : ViewContext.ViewData["DynamicForm:ComponentName"] as string ?? string.Empty;

        if (properties.Count == 0)
            return;

        // Labels, help and dropdown texts in the admin's language (absent outside the CMS's DI: English).
        if (ViewContext.HttpContext.RequestServices.GetService<ICmsTextLocalizer>() is { } text)
            FormPropertyLocalizer.Localize(properties, modelType, text);

        // Widget configuration forms carry, per relation property, the "inherit from parent" choices and
        // the stored bindings (DynamicConfigurationForm.Render); every other form has neither.
        var inheritOptions = ViewContext.ViewData[InheritOptionsViewDataKey]
            as IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>;
        var inheritBindings = ViewContext.ViewData[InheritBindingsViewDataKey]
            as IReadOnlyDictionary<string, InheritBinding>;
        var inheritByDefault = ViewContext.ViewData[InheritByDefaultViewDataKey] is true;
        var locked = ViewContext.ViewData[LockedPropertiesViewDataKey] as IReadOnlyCollection<string>
            ?? Array.Empty<string>();
        var lockedHelp = ViewContext.ViewData[LockedHelpHtmlViewDataKey] as string ?? string.Empty;

        var vch = ViewContext.HttpContext.RequestServices.GetRequiredService<IViewComponentHelper>();
        ((IViewContextAware)vch).Contextualize(ViewContext);

        var sb = new StringBuilder();
        var currentGroup = (string?)null;
        var i = 0;

        while (i < properties.Count)
        {
            var prop = properties[i];

            // Render group heading if entering a new group
            if (!string.IsNullOrEmpty(prop.Group) && prop.Group != currentGroup)
            {
                if (currentGroup != null)
                {
                    sb.AppendLine("</div>");
                }
                currentGroup = prop.Group;
                sb.AppendLine($"<div class=\"form-group-section mt-4\">");
                sb.AppendLine($"<h3 class=\"subtitle is-5\">{HtmlEncoder.Default.Encode(prop.Group)}</h3>");
            }
            else if (string.IsNullOrEmpty(prop.Group) && currentGroup != null)
            {
                sb.AppendLine("</div>");
                currentGroup = null;
            }

            // Check if this starts a horizontal group (GroupWithNext)
            if (prop.GroupWithNext)
            {
                var groupElements = new List<string>();

                while (i < properties.Count)
                {
                    var groupProp = properties[i];
                    var fieldContext = BuildFieldContext(groupProp, model, componentName, inheritOptions, inheritBindings, inheritByDefault);
                    var componentInfo = await _resolver.ResolveAsync(groupProp, ViewContext.HttpContext.RequestAborted);

                    if (componentInfo != null)
                    {
                        var fieldContent = await vch.InvokeAsync(componentInfo.ViewComponentName, new { field = fieldContext });
                        if (fieldContent is IHtmlContent hc)
                        {
                            using var writer = new StringWriter();
                            hc.WriteTo(writer, HtmlEncoder.Default);
                            groupElements.Add(Lock(writer.ToString(), groupProp, locked, lockedHelp));
                        }
                    }

                    i++;
                    if (!groupProp.GroupWithNext)
                        break;
                }

                if (groupElements.Count > 0)
                {
                    sb.AppendLine("<div class=\"field is-horizontal\">");
                    sb.AppendLine("<div class=\"field-body\">");
                    foreach (var html in groupElements)
                    {
                        sb.Append(html);
                    }
                    sb.AppendLine("</div>");
                    sb.AppendLine("</div>");
                }
            }
            else
            {
                var fieldContext = BuildFieldContext(prop, model, componentName, inheritOptions, inheritBindings, inheritByDefault);
                var componentInfo = await _resolver.ResolveAsync(prop, ViewContext.HttpContext.RequestAborted);

                if (componentInfo != null)
                {
                    var fieldContent = await vch.InvokeAsync(componentInfo.ViewComponentName, new { field = fieldContext });
                    if (fieldContent is IHtmlContent hc)
                    {
                        using var writer = new StringWriter();
                        hc.WriteTo(writer, HtmlEncoder.Default);
                        sb.Append(Lock(writer.ToString(), prop, locked, lockedHelp));
                    }
                }

                i++;
            }
        }

        // Close any open group
        if (currentGroup != null)
        {
            sb.AppendLine("</div>");
        }

        output.Content.SetHtmlContent(sb.ToString());
    }

    /// <summary>A locked field's markup in an <c>inert</c> wrapper plus the help; any other field unchanged.</summary>
    private static string Lock(string html, FormPropertyInfo prop, IReadOnlyCollection<string> locked, string help)
    {
        if (!locked.Contains(prop.Name, StringComparer.OrdinalIgnoreCase))
            return html;

        return $"<div class=\"form-field-locked\" data-locked-field=\"{HtmlEncoder.Default.Encode(prop.Name)}\">"
            + $"<div inert>{html}</div>"
            + (help.Length > 0 ? $"<p class=\"help\">{help}</p>" : string.Empty)
            + "</div>";
    }

    private FormFieldContext BuildFieldContext(
        FormPropertyInfo prop,
        object model,
        string componentName,
        IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>? inheritOptions,
        IReadOnlyDictionary<string, InheritBinding>? inheritBindings,
        bool inheritByDefault)
    {
        var value = GetModelValue(model, prop.Name);
        var nameAttr = Binding == FormFieldBinding.Model ? prop.Name : string.Empty;

        return new FormFieldContext
        {
            Property = prop,
            Value = value,
            Mode = Mode,
            RenderMode = prop.RenderMode,
            ComponentName = componentName,
            InputName = nameAttr,
            ElementId = Binding == FormFieldBinding.Json ? _jsonIdPrefix + prop.Name : prop.Name,
            JsonBound = Binding == FormFieldBinding.Json,
            InheritOptions = inheritOptions?.GetValueOrDefault(prop.Name) ?? [],
            InheritBinding = inheritBindings?.GetValueOrDefault(prop.Name),
            InheritByDefault = inheritByDefault
        };
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private static object? GetModelValue(object? model, string propertyName)
    {
        if (model == null)
            return null;

        var prop = model.GetType().GetProperty(propertyName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        return prop?.GetValue(model);
    }
}
