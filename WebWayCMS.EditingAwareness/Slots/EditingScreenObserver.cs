using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Admin.Slots;

/// <summary>Describes each opened screen for concurrent editing awareness.</summary>
public sealed class EditingScreenObserver : IAdminScreenObserver
{
    private readonly IEditingAwarenessModel _model;

    public EditingScreenObserver(IEditingAwarenessModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
    }

    public Task OpeningAsync(AdminScreen screen, Controller controller, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(controller);
        // A failed save posts the cursor of the form it re-renders, so the changes since it first loaded still show.
        return AdminEditingScreens.DescribeAsync(controller, _model, screen.ContentType, screen.NodeId, screen.Screen,
            AdminEditingScreens.PostedCursor(controller.Request), ct);
    }
}
