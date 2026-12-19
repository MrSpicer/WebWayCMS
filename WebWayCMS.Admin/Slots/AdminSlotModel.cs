namespace WebWayCMS.Admin.Slots;

/// <summary>The model of <c>_AdminSlot</c>: which slot to render, and the context it documents.</summary>
public sealed record AdminSlotModel(AdminSlot Slot, object? Context = null);
