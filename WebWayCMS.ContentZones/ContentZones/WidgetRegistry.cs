using System.Reflection;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Registrations;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Forms;

namespace WebWayCMS.ContentZones;

/// <summary>
/// Singleton registry of content zone widgets, backed by the <c>WidgetRegistrations</c> table. Serves an
/// immutable snapshot from a <see cref="RegistryCache{T}"/>: the <c>Async</c> getters load it without blocking a
/// thread, the synchronous ones are for synchronous callers only.
/// </summary>
public class WidgetRegistry : IWidgetRegistry
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    private readonly RegistryCache<Snapshot> _cache;

    private sealed record Snapshot(
        IReadOnlyList<WidgetRegistrationInfo> All,
        Dictionary<string, WidgetRegistrationInfo> ByName,
        Dictionary<string, IReadOnlyList<WidgetRegistrationInfo>> ByCategory,
        IReadOnlyList<string> Categories)
    {
        public static readonly Snapshot Empty = new(
            Array.Empty<WidgetRegistrationInfo>(),
            new Dictionary<string, WidgetRegistrationInfo>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, IReadOnlyList<WidgetRegistrationInfo>>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<string>());
    }

    public WidgetRegistry(IServiceScopeFactory scopeFactory, TimeProvider? time = null, ISiteContext? siteContext = null)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        _cache = new RegistryCache<Snapshot>(
            "widget",
            scopeFactory,
            async (services, ct) => BuildSnapshot(await services.GetRequiredService<IWidgetRegistrationService>().GetActiveAsync(ct)),
            Snapshot.Empty,
            RefreshInterval,
            snapshot => snapshot.All.Count > 0,
            time,
            siteContext);
    }

    public IReadOnlyList<WidgetRegistrationInfo> GetAllComponents() => _cache.Get().All;

    public async Task<IReadOnlyList<WidgetRegistrationInfo>> GetAllComponentsAsync(CancellationToken ct = default)
        => (await _cache.GetAsync(ct)).All;

    public WidgetRegistrationInfo? GetByName(string componentName)
        => string.IsNullOrEmpty(componentName) ? null : _cache.Get().ByName.GetValueOrDefault(componentName);

    public async Task<WidgetRegistrationInfo?> GetByNameAsync(string componentName, CancellationToken ct = default)
        => string.IsNullOrEmpty(componentName) ? null : (await _cache.GetAsync(ct)).ByName.GetValueOrDefault(componentName);

    public IReadOnlyList<string> GetCategories() => _cache.Get().Categories;

    public IReadOnlyList<WidgetRegistrationInfo> GetByCategory(string category)
    {
        if (string.IsNullOrEmpty(category))
            return Array.Empty<WidgetRegistrationInfo>();
        return _cache.Get().ByCategory.TryGetValue(category, out var list)
            ? list
            : Array.Empty<WidgetRegistrationInfo>();
    }

    public IReadOnlyDictionary<string, IReadOnlyList<WidgetRegistrationInfo>> GetComponentsByCategory()
        => _cache.Get().ByCategory;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<WidgetRegistrationInfo>>> GetComponentsByCategoryAsync(
        CancellationToken ct = default)
        => (await _cache.GetAsync(ct)).ByCategory;

    public object? CreateDefaultConfiguration(string componentName)
        => CreateDefault(componentName, GetByName(componentName));

    public async Task<object?> CreateDefaultConfigurationAsync(string componentName, CancellationToken ct = default)
        => CreateDefault(componentName, await GetByNameAsync(componentName, ct));

    private static object? CreateDefault(string componentName, WidgetRegistrationInfo? info)
    {
        if (info == null || string.IsNullOrEmpty(info.ConfigurationTypeName))
            return null;

        try
        {
            var type = ResolveType(info.ConfigurationTypeName);
            if (type == null)
                return null;
            return Activator.CreateInstance(type);
        }
        catch (Exception ex)
        {
            Serilog.Log.ForContext<WidgetRegistry>()
                .Warning(ex, "Failed to create default configuration for component '{ComponentName}'.", componentName);
            return null;
        }
    }

    public IReadOnlyList<string> ValidateConfiguration(string componentName, object configuration)
        => ValidateConfiguration(componentName, configuration, null);

    public IReadOnlyList<string> ValidateConfiguration(string componentName, object configuration, WidgetDisplayMode? displayMode)
        => ValidateConfiguration(componentName, configuration, displayMode, Array.Empty<string>());

    public IReadOnlyList<string> ValidateConfiguration(
        string componentName, object configuration, WidgetDisplayMode? displayMode, IReadOnlyCollection<string> requiredExempt)
    {
        ArgumentNullException.ThrowIfNull(requiredExempt);
        return Validate(componentName, GetByName(componentName), configuration, displayMode, requiredExempt);
    }

    public async Task<IReadOnlyList<string>> ValidateConfigurationAsync(
        string componentName, object configuration, WidgetDisplayMode? displayMode,
        IReadOnlyCollection<string> requiredExempt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(requiredExempt);
        return Validate(componentName, await GetByNameAsync(componentName, ct), configuration, displayMode, requiredExempt);
    }

    private static List<string> Validate(
        string componentName, WidgetRegistrationInfo? info, object configuration, WidgetDisplayMode? displayMode,
        IReadOnlyCollection<string> requiredExempt)
    {
        var errors = new List<string>();

        if (info == null)
        {
            errors.Add($"Unknown component: {componentName}");
            return errors;
        }

        if (string.IsNullOrEmpty(info.ConfigurationTypeName))
            return errors;

        var configType = ResolveType(info.ConfigurationTypeName);
        if (configType == null)
            return errors;

        object? configObj = configuration;
        if (configuration is string jsonString)
        {
            try
            {
                configObj = JsonSerializer.Deserialize(jsonString, configType, CmsJson.CaseInsensitive);
            }
            catch (JsonException ex)
            {
                errors.Add($"Invalid JSON: {ex.Message}");
                return errors;
            }
        }

        if (configObj == null)
        {
            errors.Add("Configuration is required.");
            return errors;
        }

        // A field tagged for the other display mode is not on this item's form, so it is not checked.
        foreach (var propInfo in info.Properties.Where(p => p.AppliesTo(displayMode)))
        {
            var prop = configType.GetProperty(propInfo.Name);
            if (prop == null)
                continue;

            var value = prop.GetValue(configObj);

            if (propInfo.IsRequired && FormPropertyConstraints.IsMissing(value)
                && !requiredExempt.Contains(propInfo.Name, StringComparer.OrdinalIgnoreCase))
                errors.Add($"{propInfo.Label} is required.");

            errors.AddRange(FormPropertyConstraints.Check(propInfo, value));
        }

        return errors;
    }

    public void Invalidate() => _cache.Invalidate();

    private static Snapshot BuildSnapshot(List<WidgetRegistrationDTO> dtos)
    {
        var all = new List<WidgetRegistrationInfo>(dtos.Count);
        var byName = new Dictionary<string, WidgetRegistrationInfo>(StringComparer.OrdinalIgnoreCase);
        var byCategoryDict = new Dictionary<string, List<WidgetRegistrationInfo>>(StringComparer.OrdinalIgnoreCase);

        foreach (var dto in dtos)
        {
            var info = new WidgetRegistrationInfo
            {
                Name = dto.ComponentName,
                DisplayName = dto.DisplayName,
                Description = dto.Description,
                Category = dto.Category,
                IconClass = dto.IconClass,
                Order = dto.Order,
                ConfigurationTypeName = dto.ConfigurationTypeName,
                SupportsList = dto.SupportsList,
                Properties = DeserializePropertyDefinitions(dto.PropertyDefinitionsJson)
            };

            all.Add(info);
            byName[info.Name] = info;

            if (!byCategoryDict.TryGetValue(info.Category, out var categoryList))
            {
                categoryList = new List<WidgetRegistrationInfo>();
                byCategoryDict[info.Category] = categoryList;
            }
            categoryList.Add(info);
        }

        all.Sort((a, b) =>
        {
            var catCompare = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
            if (catCompare != 0) return catCompare;
            var orderCompare = a.Order.CompareTo(b.Order);
            return orderCompare != 0 ? orderCompare : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        });

        var byCategory = byCategoryDict.ToDictionary(
            kvp => kvp.Key,
            kvp => (IReadOnlyList<WidgetRegistrationInfo>)kvp.Value.AsReadOnly(),
            StringComparer.OrdinalIgnoreCase);

        var categories = (IReadOnlyList<string>)byCategoryDict.Keys.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList().AsReadOnly();

        return new Snapshot(all.AsReadOnly(), byName, byCategory, categories);
    }

    private static List<FormPropertyInfo> DeserializePropertyDefinitions(string json)
        => PropertyDefinitionsJson.Deserialize(json);

    internal static Type? ResolveType(string typeName) => ClrTypeResolver.Resolve(typeName);
}
