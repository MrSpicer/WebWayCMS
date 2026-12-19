using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Admin.Slots;

namespace WebWayCMS.Media;

/// <summary>The image picker's script, on every admin screen that can hold a form.</summary>
public sealed class MediaPickerSlotViewComponent : ViewComponent
{
    public IViewComponentResult Invoke(AdminSlot slot, object? context) => View(slot.ToString());
}
