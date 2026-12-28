namespace WebWayCMS.ContentDelivery.Models;

/// <summary>A widget in a zone.</summary>
/// <param name="Widget">The widget's name.</param>
/// <param name="View">The view variant chosen for it; <c>default</c> when none is.</param>
/// <param name="Display"><c>single</c> or <c>list</c>.</param>
/// <param name="Settings">Its settings by name, those it inherits from its page or container filled in.</param>
/// <param name="Zones">The zones inside it.</param>
public sealed record DeliveredWidget(
    Guid Id, string Widget, string View, string Display, IReadOnlyDictionary<string, object?> Settings, IReadOnlyList<DeliveredZone> Zones);
