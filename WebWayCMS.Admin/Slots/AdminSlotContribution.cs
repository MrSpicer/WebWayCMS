namespace WebWayCMS.Admin.Slots;

/// <summary>
/// A module's view component for one <see cref="AdminSlot"/>. It is invoked with <c>slot</c> (so one component can fill
/// several) and <c>context</c> (what the slot documents, or null), and renders nothing when it has nothing to show.
/// </summary>
public sealed record AdminSlotContribution(AdminSlot Slot, Type Component);
