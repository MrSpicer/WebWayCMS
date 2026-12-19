using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Admin.Slots;

/// <summary>
/// Concurrent editing awareness on the shared screens: the meta tag that turns the script on, the banner region of an
/// editing screen, and the script. Nothing while the feature is off.
/// </summary>
public sealed class EditingAwarenessSlotViewComponent : ViewComponent
{
    private readonly IEditingAwarenessModel _model;

    public EditingAwarenessSlotViewComponent(IEditingAwarenessModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
    }

    public IViewComponentResult Invoke(AdminSlot slot, object? context)
    {
        if (!_model.Enabled)
            return Content(string.Empty);
        if (slot != AdminSlot.ScreenNotice)
            return View(slot.ToString(), _model.HeartbeatSeconds);
        return ViewData[EditingAwarenessViewModel.ViewDataKey] is EditingAwarenessViewModel screen
            ? View(slot.ToString(), screen)
            : Content(string.Empty);
    }
}
