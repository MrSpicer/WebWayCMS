using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Forms;
using WebWayCMS.Pages;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Models.Page;

internal sealed class PageRegistryHandler : IAdminRegistryHandler
{
    private readonly IPageControllerRegistry _registry;
    private readonly IViewDiscoveryService _viewDiscovery;
    private readonly IThemeViewDiscovery? _themeViews;

    public PageRegistryHandler(IPageControllerRegistry registry, IViewDiscoveryService viewDiscovery, IThemeViewDiscovery? themeViews = null)
    {
        _registry = registry;
        _viewDiscovery = viewDiscovery ?? throw new ArgumentNullException(nameof(viewDiscovery));
        _themeViews = themeViews;
    }

    public string ItemContentType => PageComponentDescriber.PageContentType;

    public async Task<IActionResult> GetAllAsync(CancellationToken ct = default)
    {
        var controllers = (await _registry.GetAllControllersAsync(ct)).Select(c => new
        {
            name = c.Name,
            displayName = c.DisplayName,
            description = c.Description,
            category = c.Category
        }).ToList();

        return new JsonResult(controllers);
    }

    public async Task<IActionResult> GetPropertiesAsync(string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new BadRequestObjectResult(new { error = "Controller name is required." });

        var controller = await _registry.GetByNameAsync(name, ct);
        if (controller == null)
            return new NotFoundObjectResult(new { error = $"Controller '{name}' not found." });

        var properties = controller.Properties.Select(p => new
        {
            name = p.Name,
            label = p.Label,
            helpText = p.HelpText,
            placeholder = p.Placeholder,
            editorType = p.EditorType.ToString().ToLowerInvariant(),
            isRequired = p.IsRequired,
            defaultValue = p.DefaultValue,
            order = p.Order,
            group = p.Group,
            entityType = p.EntityType,
            dropdownOptions = p.DropdownOptions,
            viewComponentName = p.ViewComponentName,
            min = p.Min,
            max = p.Max,
            maxLength = p.MaxLength
        }).OrderBy(p => p.order).ToList();

        var views = _themeViews is not null
            ? _themeViews.GetControllerViews(name)
            : _viewDiscovery.GetControllerViews(name).Select(v => new ThemeViewOption(v, v)).ToList();
        var availableViews = views.Select(v => new { value = v.Value, label = v.Label }).ToList();

        return new JsonResult(new
        {
            controllerName = controller.Name,
            displayName = controller.DisplayName,
            category = controller.Category,
            availableViews,
            properties
        });
    }

    /// <remarks>Page controllers have no display modes and a page never inherits, so those arguments are ignored.</remarks>
    public async Task<IActionResult> GetFormAsync(
        string name,
        string? valuesJson,
        WidgetDisplayMode? displayMode = null,
        IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>? inheritOptions = null,
        bool inheritByDefault = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new BadRequestObjectResult(new { error = "Controller name is required." });

        var controller = await _registry.GetByNameAsync(name, ct);
        if (controller == null)
            return new NotFoundObjectResult(new { error = $"Controller '{name}' not found." });

        object? instance = null;
        if (controller.ConfigurationType != null)
            instance = WebWayCMS.Forms.DynamicConfigurationForm.Materialize(controller.ConfigurationType, valuesJson);

        return WebWayCMS.Forms.DynamicConfigurationForm.Render(instance);
    }
}
