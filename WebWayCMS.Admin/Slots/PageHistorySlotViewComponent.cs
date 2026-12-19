using Microsoft.AspNetCore.Mvc;

namespace WebWayCMS.Admin.Slots;

/// <summary>The zone editor's link to the page's (or page layout's) history.</summary>
public sealed class PageHistorySlotViewComponent : ViewComponent
{
    public IViewComponentResult Invoke(AdminSlot slot, object? context) => View(slot.ToString(), context);
}
