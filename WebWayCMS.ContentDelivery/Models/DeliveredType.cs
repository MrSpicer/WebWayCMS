namespace WebWayCMS.ContentDelivery.Models;

/// <summary>A content type the API returns.</summary>
public sealed record DeliveredType(string Type, string DisplayName, IReadOnlyList<DeliveredField> Fields);
