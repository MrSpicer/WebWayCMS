using WebWayCMS.ContentDelivery.Models;

namespace WebWayCMS.ContentDelivery;

/// <summary>The published items the delivery API returns, in the request's language. Null means there is no such type or item.</summary>
public interface IContentDeliveryReader
{
    /// <summary>The types the API returns, by key.</summary>
    IReadOnlyList<DeliveredType> GetTypes();

    /// <summary>One page of the type's items, newest first.</summary>
    Task<DeliveredList?> ListAsync(string type, int skip, int take, CancellationToken ct = default);

    /// <summary>One item.</summary>
    Task<DeliveredItem?> GetAsync(string type, Guid id, CancellationToken ct = default);

    /// <summary>The newest item with the slug.</summary>
    Task<DeliveredItem?> GetBySlugAsync(string type, string slug, CancellationToken ct = default);
}
