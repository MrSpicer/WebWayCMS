using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Controllers.Admin.Handlers;

namespace WebWayCMS.Core.Tests;

/// <summary>
/// Minimal IAdminRegistryHandler that does NOT override GetFormAsync, so the default
/// interface implementation (returns NotFoundResult) is executed for coverage.
/// </summary>
internal sealed class MinimalRegistryHandler : IAdminRegistryHandler
{
    public Task<IActionResult> GetAllAsync(CancellationToken ct = default) => Task.FromResult<IActionResult>(new JsonResult(new { }));
    public Task<IActionResult> GetPropertiesAsync(string name, CancellationToken ct = default) => Task.FromResult<IActionResult>(new JsonResult(new { }));
}
