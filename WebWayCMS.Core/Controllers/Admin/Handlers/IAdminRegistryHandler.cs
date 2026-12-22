using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Forms;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// Exposes a component/controller registry as admin JSON endpoints.
/// Implemented by handlers that have an associated registry (pages, contentzones).
/// </summary>
public interface IAdminRegistryHandler
{
    /// <summary>
    /// The content type whose items use these entries as their component (zone items for widgets, pages for page types),
    /// so an entry's form shows only the settings the user may view; null when the entries are no component.
    /// </summary>
    string? ItemContentType => null;

    /// <summary>GET /wadmin/{contentType}/registry — returns all registered entries.</summary>
    Task<IActionResult> GetAllAsync(CancellationToken ct = default);

    /// <summary>GET /wadmin/{contentType}/registry/{name}/properties — returns properties for one entry.</summary>
    Task<IActionResult> GetPropertiesAsync(string name, CancellationToken ct = default);

    /// <summary>
    /// POST /wadmin/{contentType}/registry/{name}/form — returns server-rendered form HTML for a configuration
    /// instance, with optional pre-populated values. <paramref name="displayMode"/> renders only the fields tagged
    /// for that widget display mode (null renders every field; page controllers have no display modes).
    /// <paramref name="inheritOptions"/> are a widget's "inherit from parent" choices (per property name, from the
    /// item's ancestors); with <paramref name="inheritByDefault"/> (a widget being added to a parent's zone) a
    /// field with options and nothing stored starts in inherit mode on its first option. Registries whose entries
    /// never inherit (page controllers: a page is the root) ignore both. Default returns 404.
    /// </summary>
    Task<IActionResult> GetFormAsync(
        string name,
        string? valuesJson,
        WidgetDisplayMode? displayMode = null,
        IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>? inheritOptions = null,
        bool inheritByDefault = false,
        CancellationToken ct = default)
        => Task.FromResult<IActionResult>(new NotFoundResult());
}
