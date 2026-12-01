using WebWayCMS.ContentZones;

namespace WebWayCMS.Services.WidgetInheritance;

/// <summary>
/// Fills a widget configuration's "inherit from parent" fields from what its ancestors render. Registered in
/// both deployment modes: it reads only relation rows at the read context, never the admin relation registry.
/// </summary>
public interface IWidgetInheritanceResolver
{
    /// <summary>
    /// Writes the resolved ids into every property <paramref name="configuration"/> binds
    /// (<see cref="WidgetConfiguration.InheritBindings"/>). An unresolvable binding leaves the field empty.
    /// </summary>
    Task ResolveAsync(WidgetContext context, WidgetConfiguration configuration, CancellationToken ct = default);
}
