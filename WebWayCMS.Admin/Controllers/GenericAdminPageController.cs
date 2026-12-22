using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers;

/// <summary>
/// A generic page controller for rendering admin-only content pages.
/// </summary>
[RequirePermission(KernelPermissions.UseAdmin)]
[PageController(
    DisplayName = "Generic Admin Page",
    Description = "A simple admin-only page with configurable heading and content",
    Category = "General",
    ConfigurationType = typeof(GenericPageConfiguration),
    Order = 1)]
public class GenericAdminPageController : PageControllerBase<GenericPageConfiguration>
{
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<GenericAdminPageController>();

    public GenericAdminPageController()
    {
    }

    public override Task<IActionResult> Index()
    {
        _logger.Information("Rendering generic admin page: {PageId} - {PageTitle}",
            CurrentPage?.Version.Node.Id,
            CurrentPage?.Version.Title);

        var config = PageConfig.SanitizedForRender();

        var viewName = CurrentPage?.ViewName;
        if (!string.IsNullOrWhiteSpace(viewName))
            return Task.FromResult<IActionResult>(View(viewName, config));

        return Task.FromResult<IActionResult>(View(config));
    }
}