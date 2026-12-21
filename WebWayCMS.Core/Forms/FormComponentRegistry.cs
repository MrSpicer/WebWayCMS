using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Registrations;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Forms;

namespace WebWayCMS.Forms;

/// <summary>
/// Singleton registry of form components, backed by the <c>FormComponentRegistration</c>
/// content type. Serves an immutable snapshot from a <see cref="RegistryCache{T}"/>: the <c>Async</c> getters
/// load it without blocking a thread, the synchronous ones are for synchronous callers only.
/// </summary>
public sealed class FormComponentRegistry : IFormComponentRegistry
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(5);

    private readonly RegistryCache<Snapshot> _cache;

    private sealed record Snapshot(
        IReadOnlyList<FormComponentInfo> All,
        Dictionary<string, FormComponentInfo> ByName,
        Dictionary<EditorType, FormComponentInfo> ByEditorType,
        Dictionary<Type, FormComponentInfo> DefaultsByType)
    {
        public static readonly Snapshot Empty = new(
            Array.Empty<FormComponentInfo>(),
            new Dictionary<string, FormComponentInfo>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<EditorType, FormComponentInfo>(),
            new Dictionary<Type, FormComponentInfo>());
    }

    public FormComponentRegistry(IServiceScopeFactory scopeFactory, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        _cache = new RegistryCache<Snapshot>(
            "form component",
            scopeFactory,
            LoadAsync,
            Snapshot.Empty,
            RefreshInterval,
            snapshot => snapshot.All.Count > 0,
            time);
    }

    /// <summary>The installation's own rows: whichever tenant's request loads them, only the main database has any.</summary>
    private static async Task<Snapshot> LoadAsync(IServiceProvider services, CancellationToken ct)
    {
        using var main = TenantOverrideScope.Use(TenantDefaults.DefaultTenantId);
        return BuildSnapshot(await services.GetRequiredService<IFormComponentRegistrationService>().GetActiveAsync(ct));
    }

    public IReadOnlyList<FormComponentInfo> GetAll() => _cache.Get().All;

    public async Task<IReadOnlyList<FormComponentInfo>> GetAllAsync(CancellationToken ct = default)
        => (await _cache.GetAsync(ct)).All;

    public FormComponentInfo? GetByName(string name)
        => string.IsNullOrEmpty(name) ? null : _cache.Get().ByName.GetValueOrDefault(name);

    public async Task<FormComponentInfo?> GetByNameAsync(string name, CancellationToken ct = default)
        => string.IsNullOrEmpty(name) ? null : (await _cache.GetAsync(ct)).ByName.GetValueOrDefault(name);

    public FormComponentInfo? GetForEditorType(EditorType editorType)
        => _cache.Get().ByEditorType.GetValueOrDefault(editorType);

    public async Task<FormComponentInfo?> GetForEditorTypeAsync(EditorType editorType, CancellationToken ct = default)
        => (await _cache.GetAsync(ct)).ByEditorType.GetValueOrDefault(editorType);

    public FormComponentInfo? GetDefaultFor(Type clrType)
        => clrType == null ? null : DefaultFor(_cache.Get(), clrType);

    public async Task<FormComponentInfo?> GetDefaultForAsync(Type clrType, CancellationToken ct = default)
        => clrType == null ? null : DefaultFor(await _cache.GetAsync(ct), clrType);

    public void Invalidate() => _cache.Invalidate();

    private static FormComponentInfo? DefaultFor(Snapshot snapshot, Type clrType)
        => snapshot.DefaultsByType.GetValueOrDefault(Nullable.GetUnderlyingType(clrType) ?? clrType);

    private static Snapshot BuildSnapshot(List<FormComponentRegistrationDTO> dtos)
    {
        var all = new List<FormComponentInfo>(dtos.Count);
        var byName = new Dictionary<string, FormComponentInfo>(StringComparer.OrdinalIgnoreCase);
        var byEditorType = new Dictionary<EditorType, FormComponentInfo>();
        var defaultCandidates = new Dictionary<Type, List<FormComponentInfo>>();

        foreach (var dto in dtos)
        {
            var info = new FormComponentInfo
            {
                Name = dto.ComponentName,
                ViewComponentName = dto.ViewComponentName,
                DisplayName = dto.DisplayName,
                Description = dto.Description,
                Category = dto.Category,
                IconClass = dto.IconClass,
                Order = dto.Order,
                DataTypeNames = DeserializeDataTypeNames(dto.DataTypeNamesJson),
                EditorTypeAlias = string.IsNullOrEmpty(dto.EditorTypeAlias)
                    ? null
                    : Enum.TryParse<EditorType>(dto.EditorTypeAlias, out var et) ? et : null,
                IsDefaultForType = dto.IsDefaultForType
            };

            all.Add(info);
            byName[info.Name] = info;

            if (info.EditorTypeAlias.HasValue)
                byEditorType[info.EditorTypeAlias.Value] = info;

            if (info.IsDefaultForType)
            {
                foreach (var typeName in info.DataTypeNames)
                {
                    var type = ClrTypeResolver.Resolve(typeName);
                    if (type != null)
                    {
                        if (!defaultCandidates.TryGetValue(type, out var candidates))
                        {
                            candidates = new List<FormComponentInfo>();
                            defaultCandidates[type] = candidates;
                        }
                        candidates.Add(info);
                    }
                }
            }
        }

        var defaultsByType = new Dictionary<Type, FormComponentInfo>();
        foreach (var (type, candidates) in defaultCandidates)
        {
            candidates.Sort((a, b) =>
            {
                var orderCompare = a.Order.CompareTo(b.Order);
                return orderCompare != 0
                    ? orderCompare
                    : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            defaultsByType[type] = candidates[0];

            if (candidates.Count > 1)
            {
                Serilog.Log.ForContext<FormComponentRegistry>()
                    .Warning("Multiple default form components for type {Type}: {Candidates}. Selected '{Selected}'.",
                        type.Name, string.Join(", ", candidates.Select(c => c.Name)), candidates[0].Name);
            }
        }

        all.Sort((a, b) =>
        {
            var catCompare = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
            if (catCompare != 0) return catCompare;
            var orderCompare = a.Order.CompareTo(b.Order);
            return orderCompare != 0
                ? orderCompare
                : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        });

        return new Snapshot(
            all.AsReadOnly(),
            byName,
            byEditorType,
            defaultsByType);
    }

    private static List<string> DeserializeDataTypeNames(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "[]")
            return new List<string>();

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, CmsJson.CaseInsensitive) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }
}
