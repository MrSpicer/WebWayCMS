using WebWayCMS.Pages;

namespace WebWayCMS.ContentDelivery.Models;

/// <summary>The page at a URL, with what the site shows on it.</summary>
/// <param name="Culture">The language served, which may be a fallback of the one the URL names.</param>
/// <param name="PageType">The page type's name.</param>
/// <param name="Settings">The page type's settings by name.</param>
/// <param name="RouteValues">What the URL holds beyond the page's own, for a widget on it (e.g. an article's <c>slug</c>).</param>
/// <param name="Head">The values of the page's head tags.</param>
/// <param name="Layout">The page layout; null when the site has none.</param>
/// <param name="Zones">The page's own zones.</param>
public sealed record DeliveredPage(
    Guid Id, string Type, string? Title, string? Slug, string Culture, DateTime? PublishedUtc, IReadOnlyDictionary<string, object?> Fields,
    string PageType, IReadOnlyDictionary<string, object?> Settings, IReadOnlyDictionary<string, object?> RouteValues,
    PageHead Head, DeliveredLayout? Layout, IReadOnlyList<DeliveredZone> Zones);
