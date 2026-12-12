using WebWayCMS.Attributes;

namespace WebWayCMS.ContentZones;

/// <summary>
/// The registered content zone widgets, loaded from the database and cached. Callers that can await use the
/// <c>Async</c> members, which never block a thread on the load; the synchronous ones are for synchronous callers.
/// </summary>
public interface IWidgetRegistry
{
    IReadOnlyList<WidgetRegistrationInfo> GetAllComponents();
    Task<IReadOnlyList<WidgetRegistrationInfo>> GetAllComponentsAsync(CancellationToken ct = default);
    WidgetRegistrationInfo? GetByName(string componentName);
    Task<WidgetRegistrationInfo?> GetByNameAsync(string componentName, CancellationToken ct = default);
    IReadOnlyList<string> GetCategories();
    IReadOnlyList<WidgetRegistrationInfo> GetByCategory(string category);
    IReadOnlyDictionary<string, IReadOnlyList<WidgetRegistrationInfo>> GetComponentsByCategory();
    Task<IReadOnlyDictionary<string, IReadOnlyList<WidgetRegistrationInfo>>> GetComponentsByCategoryAsync(CancellationToken ct = default);
    object? CreateDefaultConfiguration(string componentName);
    Task<object?> CreateDefaultConfigurationAsync(string componentName, CancellationToken ct = default);
    IReadOnlyList<string> ValidateConfiguration(string componentName, object configuration);
    // Validates only the fields that apply to displayMode (FormProperty.DisplayModes); null checks every field.
    IReadOnlyList<string> ValidateConfiguration(string componentName, object configuration, WidgetDisplayMode? displayMode);
    // As above; the properties named in requiredExempt skip the required check (relation fields bound to
    // "inherit from parent", whose value is resolved at render time). Their other constraints still apply.
    IReadOnlyList<string> ValidateConfiguration(
        string componentName, object configuration, WidgetDisplayMode? displayMode, IReadOnlyCollection<string> requiredExempt);
    Task<IReadOnlyList<string>> ValidateConfigurationAsync(
        string componentName, object configuration, WidgetDisplayMode? displayMode,
        IReadOnlyCollection<string> requiredExempt, CancellationToken ct = default);
    void Invalidate();
}
