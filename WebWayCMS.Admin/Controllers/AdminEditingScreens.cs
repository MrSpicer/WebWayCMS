using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Controllers.Admin;

/// <summary>Puts an editor screen's <see cref="EditingAwarenessViewModel"/> in ViewData.</summary>
public static class AdminEditingScreens
{
    /// <summary>
    /// Describes the screen (call it before the screen loads its data) and stores it for the layout. Does nothing
    /// without a model or with the feature off. A <paramref name="cursor"/> the client posted back (a form that
    /// re-renders after a failed save) replaces a later one, so earlier changes are still reported.
    /// </summary>
    public static async Task DescribeAsync(
        Controller controller, IEditingAwarenessModel? model, string contentType, Guid nodeId, EditorScreen screen,
        long? cursor = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (model is not { Enabled: true })
            return;

        var described = await model.DescribeScreenAsync(contentType, nodeId, screen, ct);
        if (cursor is { } posted && posted >= 0 && posted < described.Cursor)
            described = described with { Cursor = posted };
        controller.ViewData[EditingAwarenessViewModel.ViewDataKey] = new EditingAwarenessViewModel(described, model.HeartbeatSeconds);
    }

    /// <summary>The cursor a native form post carried (<see cref="EditingAwarenessViewModel.CursorFieldName"/>), if any.</summary>
    public static long? PostedCursor(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.HasFormContentType && long.TryParse(request.Form[EditingAwarenessViewModel.CursorFieldName], out var cursor)
            ? cursor
            : null;
    }
}
