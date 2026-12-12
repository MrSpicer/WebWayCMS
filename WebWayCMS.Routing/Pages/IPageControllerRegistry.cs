namespace WebWayCMS.Pages;

/// <summary>
/// Provides access to registered page controllers.
/// Implementations scan assemblies for Controllers decorated with
/// <see cref="Attributes.PageControllerAttribute"/> and build metadata.
/// The registrations are loaded from the database and cached: callers that can await use the <c>Async</c>
/// getters, which never block a thread on the load; the synchronous getters are for synchronous callers only.
/// </summary>
public interface IPageControllerRegistry
{
    IReadOnlyList<PageControllerInfo> GetAllControllers();
    Task<IReadOnlyList<PageControllerInfo>> GetAllControllersAsync(CancellationToken ct = default);
    PageControllerInfo? GetByName(string controllerName);
    Task<PageControllerInfo?> GetByNameAsync(string controllerName, CancellationToken ct = default);
    IReadOnlyList<string> GetCategories();
    IReadOnlyList<PageControllerInfo> GetByCategory(string category);
    object? CreateDefaultConfiguration(string controllerName);
    IReadOnlyList<string> ValidateConfiguration(string controllerName, object configuration);
    Task<IReadOnlyList<string>> ValidateConfigurationAsync(string controllerName, object configuration, CancellationToken ct = default);
    void Invalidate();
}