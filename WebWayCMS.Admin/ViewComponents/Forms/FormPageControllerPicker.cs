using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Forms;
using WebWayCMS.Pages;

namespace WebWayCMS.ViewComponents.Forms;

[CMSFormComponent("PageControllerPicker", DataTypes = new[] { typeof(string) },
                  EditorType = EditorType.PageControllerPicker,
                  Category = "Selection", Order = 4,
                  DisplayName = "Page Controller Picker", Description = "Dropdown populated with registered page controllers.")]
public sealed class FormPageControllerPicker : FormFieldViewComponentBase
{
    /// <summary>
    /// ViewData key: the page types the user may use (an <see cref="IReadOnlySet{T}"/> of names); when set, only those are
    /// offered, plus the page's current one.
    /// </summary>
    public const string UsableViewDataKey = "PageControllerPicker:Usable";

    private readonly IPageControllerRegistry _pageControllerRegistry;

    public FormPageControllerPicker(IPageControllerRegistry pageControllerRegistry)
    {
        _pageControllerRegistry = pageControllerRegistry ?? throw new ArgumentNullException(nameof(pageControllerRegistry));
    }

    public override IViewComponentResult Invoke(FormFieldContext field)
    {
        if (field.Mode == FormFieldMode.Read)
            return FieldView(field, field);

        var usable = ViewData[UsableViewDataKey] as IReadOnlySet<string>;
        var controllers = _pageControllerRegistry.GetAllControllers()
            .Where(c => usable == null || usable.Contains(c.Name) || string.Equals(c.Name, field.StringValue, StringComparison.OrdinalIgnoreCase));

        Dictionary<string, string> options = new();
        foreach (var c in controllers)
        {
            var label = c.DisplayName;
            if (!string.IsNullOrEmpty(c.Description))
                label += " - " + c.Description;
            options[c.Name] = label;
        }

        var viewModel = new DropdownViewModel
        {
            Field = field,
            Options = options
        };

        return FieldView(field, viewModel);
    }
}
