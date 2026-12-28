namespace WebWayCMS.ContentDelivery.Models;

/// <summary>A published item.</summary>
/// <param name="Id">The item's id, the same in every language.</param>
/// <param name="Type">Its content type.</param>
/// <param name="Title">Its title; null when visitors may not view it.</param>
/// <param name="Slug">Its slug; null when visitors may not view it.</param>
/// <param name="Culture">The language served, which may be a fallback of the one asked for; empty on a site with one language.</param>
/// <param name="PublishedUtc">When this version was published.</param>
/// <param name="Fields">The type's other fields by name.</param>
public sealed record DeliveredItem(
    Guid Id, string Type, string? Title, string? Slug, string Culture, DateTime? PublishedUtc, IReadOnlyDictionary<string, object?> Fields);
