using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Forms;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Models.ContentZone;

/// <summary>Exposes the content zone component registry as admin JSON endpoints.</summary>
internal sealed class ContentZoneRegistryHandler : IAdminRegistryHandler
{
    private readonly IWidgetRegistry _registry;
    private readonly IViewDiscoveryService _viewDiscoveryService;
    private readonly IThemeViewDiscovery? _themeViews;
    private readonly Serilog.ILogger _logger =
        Serilog.Log.ForContext<ContentZoneRegistryHandler>();

    public ContentZoneRegistryHandler(
        IWidgetRegistry registry,
        IViewDiscoveryService viewDiscoveryService,
        IThemeViewDiscovery? themeViews = null)
    {
        _registry = registry;
        _viewDiscoveryService = viewDiscoveryService;
        _themeViews = themeViews;
    }

    public string ItemContentType => ZoneItemComponentDescriber.ItemContentType;

    public async Task<IActionResult> GetAllAsync(CancellationToken ct = default)
    {
        var components = (await _registry.GetAllComponentsAsync(ct)).Select(c => new
        {
            name = c.Name,
            displayName = c.DisplayName,
            description = c.Description,
            category = c.Category,
            supportsList = c.SupportsList
        }).ToList();

        return new JsonResult(components);
    }

    public async Task<IActionResult> GetPropertiesAsync(string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new BadRequestObjectResult(new { error = "Component name is required." });

        var component = await _registry.GetByNameAsync(name, ct);
        if (component == null)
            return new NotFoundObjectResult(new { error = $"Component '{name}' not found." });

        var properties = component.Properties.Select(p =>
        {
            Dictionary<string, string> dropdownOptions = p.DropdownOptions;

            if (p.EditorType == EditorType.ViewPicker)
            {
                // The picker lists only this property's render mode's views. The component name
                // comes from the attribute when set, otherwise from the registered widget.
                var viewComponentName = string.IsNullOrWhiteSpace(p.ViewComponentName) ? component.Name : p.ViewComponentName;
                var views = _themeViews is not null
                    ? _themeViews.GetAvailableViews(viewComponentName, p.RenderMode)
                    : _viewDiscoveryService.GetAvailableViews(viewComponentName, p.RenderMode)
                        .Select(v => new ThemeViewOption(v, v)).ToList();
                if (views.Count > 0)
                {
                    dropdownOptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var view in views)
                        dropdownOptions[view.Value] = view.Label;
                }
                else
                {
                    _logger.Warning("No {Mode} views found for ViewComponent '{ComponentName}'", p.RenderMode, viewComponentName);
                    dropdownOptions = new Dictionary<string, string>();
                }
            }

            return new
            {
                name = p.Name,
                label = p.Label,
                helpText = p.HelpText,
                placeholder = p.Placeholder,
                editorType = p.EditorType.ToString().ToLowerInvariant(),
                renderMode = p.RenderMode.ToString().ToLowerInvariant(),
                displayModes = p.DisplayModes.ToString().ToLowerInvariant(),
                isRequired = p.IsRequired,
                defaultValue = p.DefaultValue,
                order = p.Order,
                group = p.Group,
                entityType = p.EntityType,
                dropdownOptions,
                viewComponentName = p.ViewComponentName,
                min = p.Min,
                max = p.Max,
                maxLength = p.MaxLength,
                // A relation field can be bound to "inherit from parent" instead of naming an item: send
                // "{name}@inherit": { "type": "<content type>", "relation": "<relation>" | null } in the config JSON.
                inheritable = p.RelationKind != null
            };
        }).OrderBy(p => p.order).ToList();

        return new JsonResult(new
        {
            componentName = component.Name,
            displayName = component.DisplayName,
            category = component.Category,
            supportsList = component.SupportsList,
            properties
        });
    }

    public async Task<IActionResult> GetFormAsync(
        string name,
        string? valuesJson,
        WidgetDisplayMode? displayMode = null,
        IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>? inheritOptions = null,
        bool inheritByDefault = false,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new BadRequestObjectResult(new { error = "Component name is required." });

        var component = await _registry.GetByNameAsync(name, ct);
        if (component == null)
            return new NotFoundObjectResult(new { error = $"Component '{name}' not found." });

        object? instance = null;
        IReadOnlyDictionary<string, InheritBinding> bindings = new Dictionary<string, InheritBinding>();
        if (!string.IsNullOrWhiteSpace(component.ConfigurationTypeName))
        {
            var configType = ClrTypeResolver.Resolve(component.ConfigurationTypeName);
            if (configType != null)
            {
                instance = WebWayCMS.Forms.DynamicConfigurationForm.Materialize(configType, valuesJson);
                bindings = ContentZoneModel.ReadInheritBindings(configType, valuesJson);
            }
        }

        return WebWayCMS.Forms.DynamicConfigurationForm.Render(
            instance, name, displayMode, inheritOptions: inheritOptions ?? new Dictionary<string, IReadOnlyList<WidgetInheritOption>>(),
            inheritBindings: bindings,
            inheritByDefault: inheritByDefault);
    }
}
