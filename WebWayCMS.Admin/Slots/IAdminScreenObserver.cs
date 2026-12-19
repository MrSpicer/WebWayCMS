using Microsoft.AspNetCore.Mvc;

namespace WebWayCMS.Admin.Slots;

/// <summary>
/// Told when an editing screen opens (or re-renders after a failed save), before it loads its data. What it finds it
/// puts in the controller's ViewData, for its own <see cref="AdminSlot"/> component to show. Not called for a modal.
/// </summary>
public interface IAdminScreenObserver
{
    Task OpeningAsync(AdminScreen screen, Controller controller, CancellationToken ct = default);
}
