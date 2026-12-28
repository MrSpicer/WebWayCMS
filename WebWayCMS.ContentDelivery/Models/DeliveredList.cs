namespace WebWayCMS.ContentDelivery.Models;

/// <summary>One page of a list.</summary>
/// <param name="Total">How many items the whole list has.</param>
public sealed record DeliveredList(IReadOnlyList<DeliveredItem> Items, int Skip, int Take, int Total);
