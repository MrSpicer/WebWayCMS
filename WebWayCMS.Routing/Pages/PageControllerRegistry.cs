using System.Reflection;
using System.Text.Json;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Registrations;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Forms;

namespace WebWayCMS.Pages;

public class PageControllerRegistry : IPageControllerRegistry
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    private readonly RegistryCache<Snapshot> _cache;

    private sealed record Snapshot(
        IReadOnlyList<PageControllerInfo> All,
        Dictionary<string, PageControllerInfo> ByName,
        Dictionary<string, IReadOnlyList<PageControllerInfo>> ByCategory,
        IReadOnlyList<string> Categories)
    {
        public static readonly Snapshot Empty = new(
            Array.Empty<PageControllerInfo>(),
            new Dictionary<string, PageControllerInfo>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, IReadOnlyList<PageControllerInfo>>(StringComparer.OrdinalIgnoreCase),
            Array.Empty<string>());
    }

    public PageControllerRegistry(IServiceScopeFactory scopeFactory, TimeProvider? time = null, ISiteContext? siteContext = null)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        _cache = new RegistryCache<Snapshot>(
            "page controller",
            scopeFactory,
            async (services, ct) => BuildSnapshot(await services.GetRequiredService<IPageControllerRegistrationService>().GetActiveAsync(ct)),
            Snapshot.Empty,
            RefreshInterval,
            snapshot => snapshot.All.Count > 0,
            time,
            siteContext);
    }

    public IReadOnlyList<PageControllerInfo> GetAllControllers() => _cache.Get().All;

    public async Task<IReadOnlyList<PageControllerInfo>> GetAllControllersAsync(CancellationToken ct = default)
        => (await _cache.GetAsync(ct)).All;

    public PageControllerInfo? GetByName(string controllerName)
        => string.IsNullOrEmpty(controllerName) ? null : Find(_cache.Get(), controllerName);

    public async Task<PageControllerInfo?> GetByNameAsync(string controllerName, CancellationToken ct = default)
        => string.IsNullOrEmpty(controllerName) ? null : Find(await _cache.GetAsync(ct), controllerName);

    public IReadOnlyList<string> GetCategories() => _cache.Get().Categories;

    public IReadOnlyList<PageControllerInfo> GetByCategory(string category)
    {
        if (string.IsNullOrEmpty(category))
            return Array.Empty<PageControllerInfo>();
        return _cache.Get().ByCategory.TryGetValue(category, out var list)
            ? list
            : Array.Empty<PageControllerInfo>();
    }

    private static PageControllerInfo? Find(Snapshot snapshot, string controllerName)
        => snapshot.ByName.GetValueOrDefault(controllerName);

    public object? CreateDefaultConfiguration(string controllerName)
    {
        var info = GetByName(controllerName);
        if (info?.ConfigurationType == null)
            return null;

        try
        {
            return Activator.CreateInstance(info.ConfigurationType);
        }
        catch
        {
            return null;
        }
    }

    public IReadOnlyList<string> ValidateConfiguration(string controllerName, object configuration)
        => Validate(controllerName, GetByName(controllerName), configuration);

    public async Task<IReadOnlyList<string>> ValidateConfigurationAsync(
        string controllerName, object configuration, CancellationToken ct = default)
        => Validate(controllerName, await GetByNameAsync(controllerName, ct), configuration);

    private static List<string> Validate(string controllerName, PageControllerInfo? info, object configuration)
    {
        var errors = new List<string>();

        if (info == null)
        {
            errors.Add($"Unknown controller: {controllerName}");
            return errors;
        }

        if (info.ConfigurationType == null)
            return errors;

        object? configObj = configuration;
        if (configuration is string jsonString)
        {
            try
            {
                configObj = JsonSerializer.Deserialize(jsonString, info.ConfigurationType, CmsJson.CaseInsensitive);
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

        foreach (var propInfo in info.Properties)
        {
            var prop = info.ConfigurationType.GetProperty(propInfo.Name);
            if (prop == null)
                continue;

            var value = prop.GetValue(configObj);

            if (propInfo.IsRequired && FormPropertyConstraints.IsMissing(value))
                errors.Add($"{propInfo.Label} is required.");

            errors.AddRange(FormPropertyConstraints.Check(propInfo, value));
        }

        return errors;
    }

    public void Invalidate() => _cache.Invalidate();

    private static Snapshot BuildSnapshot(List<PageControllerRegistrationDTO> dtos)
    {
        var all = new List<PageControllerInfo>(dtos.Count);
        var byName = new Dictionary<string, PageControllerInfo>(StringComparer.OrdinalIgnoreCase);
        var byCategory = new Dictionary<string, List<PageControllerInfo>>(StringComparer.OrdinalIgnoreCase);

        foreach (var dto in dtos)
        {
            var controllerType = ResolveType(dto.ControllerTypeName) ?? typeof(object);
            Type? configurationType = null;
            if (!string.IsNullOrWhiteSpace(dto.ConfigurationTypeName))
                configurationType = ResolveType(dto.ConfigurationTypeName);

            var info = new PageControllerInfo
            {
                Name = dto.ControllerName,
                DisplayName = dto.DisplayName,
                Description = dto.Description,
                Category = dto.Category,
                IconClass = dto.IconClass,
                Order = dto.Order,
                ControllerType = controllerType,
                ConfigurationType = configurationType,
                Properties = DeserializePropertyDefinitions(dto.PropertyDefinitionsJson)
            };

            all.Add(info);
            byName[info.Name] = info;

            if (!byCategory.TryGetValue(info.Category, out var categoryList))
            {
                categoryList = new List<PageControllerInfo>();
                byCategory[info.Category] = categoryList;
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

        return new Snapshot(
            all,
            byName,
            byCategory.ToDictionary(p => p.Key, p => (IReadOnlyList<PageControllerInfo>)p.Value, StringComparer.OrdinalIgnoreCase),
            byCategory.Keys.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList());
    }

    private static List<FormPropertyInfo> DeserializePropertyDefinitions(string json)
        => PropertyDefinitionsJson.Deserialize(json);

    internal static Type? ResolveType(string typeName) => ClrTypeResolver.Resolve(typeName);
}
