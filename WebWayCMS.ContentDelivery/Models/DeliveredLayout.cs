namespace WebWayCMS.ContentDelivery.Models;

/// <summary>The page layout around a page.</summary>
/// <param name="View">The layout's view name.</param>
public sealed record DeliveredLayout(Guid Id, string View, IReadOnlyList<DeliveredZone> Zones);
