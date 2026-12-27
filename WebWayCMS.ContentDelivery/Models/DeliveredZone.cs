namespace WebWayCMS.ContentDelivery.Models;

/// <summary>A zone and its widgets, in order.</summary>
public sealed record DeliveredZone(string Name, IReadOnlyList<DeliveredWidget> Items);
