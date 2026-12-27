namespace WebWayCMS.ContentDelivery.Models;

/// <summary>A field of a content type.</summary>
/// <param name="Target">The content type whose ids the field holds; null for a plain value.</param>
/// <param name="Many">Whether it holds a list of ids.</param>
public sealed record DeliveredField(string Name, string Label, string? Target, bool Many);
