using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Models.Editing;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Controllers.Admin;

/// <summary>
/// Concurrent editing awareness for the admin screens (<c>editing-awareness.js</c>): an open editor's heartbeat
/// (presence in, presence and changes out), its leave beacon when the page closes, and the list screens' "who is
/// editing" lookup. Every action answers 404 while the feature is off, and on a rendering-only host (whose
/// application parts include this controller but which registers no editing model).
/// </summary>
[RequirePermission(KernelPermissions.UseAdmin)]
[Route("wadmin/editing")]
public class AdminEditingController : Controller
{
    private readonly IEditingAwarenessModel? _model;

    public AdminEditingController(IEditingAwarenessModel? model = null)
    {
        _model = model;
    }

    private bool Off => _model is not { Enabled: true };

    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>Records a heartbeat and answers who else is here and what changed since the request's cursor.</summary>
    [HttpPost("heartbeat")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Heartbeat([FromBody] EditingBeatRequest? request, CancellationToken ct)
    {
        if (Off)
            return NotFound();
        if (UserId is not { Length: > 0 } userId)
            return Forbid();
        if (request is null || !request.IsValid())
            return BadRequest(new { error = "The heartbeat is incomplete." });

        var status = await _model!.BeatAsync(userId, request, ct);
        return status is null ? Conflict(new { error = "The editor session belongs to another user." }) : Json(status);
    }

    /// <summary>Forgets the caller's editor page (sent by <c>navigator.sendBeacon</c> as a form post).</summary>
    [HttpPost("leave")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Leave([FromForm] Guid sessionId, CancellationToken ct)
    {
        if (Off)
            return NotFound();
        if (UserId is not { Length: > 0 } userId)
            return Forbid();
        if (sessionId == Guid.Empty)
            return BadRequest();

        await _model!.LeaveAsync(userId, sessionId, ct);
        return NoContent();
    }

    /// <summary>For a list screen: the open editors per listed item id.</summary>
    [HttpPost("active")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Active([FromBody] EditingActiveRequest? request, CancellationToken ct)
    {
        if (Off)
            return NotFound();
        if (UserId is not { Length: > 0 } userId)
            return Forbid();
        if (request is null)
            return BadRequest(new { error = "No item ids." });

        return Json(await _model!.ListActiveForNodesAsync(userId, request.NodeIds, ct));
    }
}
