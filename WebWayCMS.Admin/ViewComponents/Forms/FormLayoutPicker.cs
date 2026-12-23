using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Forms;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.ViewComponents.Forms;

/// <summary>
/// Dropdown of the MVC layout files a page layout can name (<see cref="IViewDiscoveryService.GetLayouts"/>:
/// <c>Views/Shared/_Layout*.cshtml</c> in the host and its packages).
/// </summary>
/// <remarks>
/// Selected by registry name (<c>FormComponent = "LayoutPicker"</c>), like <see cref="FormImagePicker"/>, so the shared
/// <see cref="EditorType"/> enum does not widen. A stored value that is no longer discovered stays selectable, so a
/// renamed file does not silently vanish on the next save.
/// </remarks>
[CMSFormComponent("LayoutPicker", DataTypes = new[] { typeof(string) },
                  Category = "Selection", Order = 6,
                  DisplayName = "Layout Picker", Description = "Dropdown populated with the MVC layout files (Views/Shared/_Layout*.cshtml).")]
public sealed class FormLayoutPicker : FormFieldViewComponentBase
{
    private readonly IViewDiscoveryService _viewDiscovery;
    private readonly IThemeViewDiscovery? _themeViews;

    public FormLayoutPicker(IViewDiscoveryService viewDiscovery, IThemeViewDiscovery? themeViews = null)
    {
        _viewDiscovery = viewDiscovery ?? throw new ArgumentNullException(nameof(viewDiscovery));
        _themeViews = themeViews;
    }

    public override IViewComponentResult Invoke(FormFieldContext field)
    {
        if (field.Mode == FormFieldMode.Read)
            return FieldView(field, field);

        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var layouts = _themeViews is not null
            ? _themeViews.GetLayouts()
            : _viewDiscovery.GetLayouts().Select(v => new ThemeViewOption(v, v)).ToList();
        foreach (var layout in layouts)
            options[layout.Value] = layout.Label;

        if (!string.IsNullOrWhiteSpace(field.StringValue) && !options.ContainsKey(field.StringValue))
            options[field.StringValue] = field.StringValue;

        return FieldView(field, new DropdownViewModel { Field = field, Options = options });
    }
}
