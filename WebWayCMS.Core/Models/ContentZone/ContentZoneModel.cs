using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Themes;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentZone;

public class ContentZoneModel : ContentWriteHandler<ContentZoneDTO>, IContentZoneModel
{
    private readonly IContentZoneService _service;

    private readonly IContentStore<ContentZoneDTO> _zoneStore;

    private readonly IContentStore<ContentZoneItemDTO> _itemStore;

    private readonly IWidgetRegistry _registry;

    private readonly IRouteRegistrationService _routeRegistration;

    private readonly IWidgetSlotDiscovery _slotDiscovery;
    private readonly IPageThemeResolver? _pageThemes;
    private readonly IThemeContext? _themeContext;
    private readonly ZoneItemPropertiesBuilder _properties;

    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<ContentZoneModel>();

    protected override IContentStore<ContentZoneDTO> Store => _zoneStore;

    /// <summary>Why an admin or MCP create of a zone is refused.</summary>
    public const string CreateRefusedMessage = "Content zones are created by the page, page layout or widget that renders them, not here.";

    public override string ContentType => "contentzones";

    public override string DisplayName => "Content Zone";

    public ContentZoneModel(
        IContentZoneService service,
        IContentStore<ContentZoneDTO> zoneStore,
        IContentStore<ContentZoneItemDTO> itemStore,
        IWidgetRegistry registry,
        IRouteRegistrationService routeRegistration,
        IWidgetSlotDiscovery slotDiscovery,
        ContentWriteServices services,
        IPageThemeResolver? pageThemes = null,
        IThemeContext? themeContext = null)
        : base(services)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _slotDiscovery = slotDiscovery ?? throw new ArgumentNullException(nameof(slotDiscovery));
        Hooks = services.Hooks;
        _zoneStore = zoneStore ?? throw new ArgumentNullException(nameof(zoneStore));
        _itemStore = itemStore ?? throw new ArgumentNullException(nameof(itemStore));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _routeRegistration = routeRegistration ?? throw new ArgumentNullException(nameof(routeRegistration));
        _pageThemes = pageThemes;
        _themeContext = themeContext;
        _properties = new ZoneItemPropertiesBuilder(registry);
    }

    /// <summary>The registration for a widget, or null when it is not registered.</summary>
    internal Task<WidgetRegistrationInfo?> GetWidgetAsync(string componentName, CancellationToken ct)
        => _registry.GetByNameAsync(componentName, ct);

    /// <summary>Asked before an item version may be deleted.</summary>
    internal ContentStoreHooks Hooks { get; }

    /// <summary>The current variant followed by its fallbacks, for item reads that learn a missing translation from the fallback.</summary>
    internal IReadOnlyList<ContentVariant> HistoryVariantChain
        => [VariantScope.Current, .. WriteVariantFallbacks];

    /// <summary>
    /// <see cref="IContentZoneService.RestoreItemVersionAsync"/>; a restore that changes a container's view
    /// moves its nested content into the restored view's zones (see <see cref="PlanSlotRemapAsync"/>).
    /// </summary>
    public async Task<(bool Success, string? ErrorMessage)> RestoreItemVersionAsync(Guid versionId, string? metadataJson, int? expectedVersionNumber, CancellationToken ct = default)
    {
        var historical = await _itemStore.GetVersionAsync(versionId, ct);
        var current = historical == null ? null : await EffectiveItemDraftAsync(historical.Version.Node.Id, ct);
        if (historical != null && current != null)
        {
            // The same document the service will store, so the remap plan is planned against what is saved.
            var restoredMetadata = metadataJson ?? historical.MetadataJson ?? "{}";
            var restored = current with
            {
                ComponentName = historical.ComponentName,
                ComponentPropertiesJson = historical.ComponentPropertiesJson,
                MetadataJson = restoredMetadata,
                IsActive = historical.IsActive
            };
            var remap = await PlanSlotRemapAsync(current, restored, ct);
            if (remap != null)
                return await _service.RestoreItemVersionAsync(versionId, restoredMetadata, expectedVersionNumber, remap, ct);
        }

        return await _service.RestoreItemVersionAsync(versionId, metadataJson, expectedVersionNumber, ct);
    }

    /// <summary>
    /// When a save changes a container's view, the moves that carry its nested content from the old view's
    /// zones into the new view's (<see cref="SlotRemapPlanner"/>), discovered by rendering both views. Null
    /// when nothing needs to move: the item owns no zone holding widgets (every ordinary widget, without a
    /// render), the item is being removed (its content stays with it, hidden), or either view's slots could
    /// not be discovered — the save then goes ahead unchanged, and stranded content shows in the page zone
    /// editor's Unplaced panel.
    /// </summary>
    internal async Task<SlotRemapPlan?> PlanSlotRemapAsync(ContentZoneItemDTO before, ContentZoneItemDTO after, CancellationToken ct)
    {
        if (!after.IsActive
            || (before.ComponentName == after.ComponentName
                && before.ComponentPropertiesJson == after.ComponentPropertiesJson
                && before.MetadataJson == after.MetadataJson))
            return null;

        var itemNodeId = before.Version.Node.Id;
        var slotsWithContent = await _service.GetOwnedSlotsWithItemsAsync(itemNodeId, ct);
        if (slotsWithContent.Count == 0)
            return null;

        var pageNodeId = await _service.GetParentPageNodeForZoneAsync(before.ContentZoneNodeId, ct);
        var theme = _pageThemes == null ? null : await _pageThemes.ResolvePageThemeAsync(pageNodeId, ct: ct);
        using var themeScope = _themeContext?.UseForPage(theme);
        var oldSlots = await _slotDiscovery.DiscoverSlotsAsync(itemNodeId, before.ComponentName, await _properties.BuildComponentPropertiesAsync(before, ct), ct);
        var newSlots = await _slotDiscovery.DiscoverSlotsAsync(itemNodeId, after.ComponentName, await _properties.BuildComponentPropertiesAsync(after, ct), ct);
        if (oldSlots == null || newSlots == null)
        {
            _logger.Warning("Could not discover the zones of {Component} item {ItemNodeId}; its content was not moved.",
                after.ComponentName, itemNodeId);
            return null;
        }

        var moves = SlotRemapPlanner.Plan(oldSlots, newSlots, slotsWithContent);
        if (moves.Count == 0)
            return null;

        var label = ItemLabel(after);
        var summary = string.Join(", ", moves.Select(m => $"{m.FromSlot} → {m.ToSlot}"));
        return new SlotRemapPlan(moves, $"{label}: layout changed; content moved ({summary})");
    }

    /// <summary>A widget's admin label, else its component name.</summary>
    internal static string ItemLabel(ContentZoneItemDTO item)
        => WidgetMetadataJson.Parse(item.MetadataJson).AdminLabel is { Length: > 0 } label ? label : item.ComponentName;

    public async Task<ContentZoneDTO?> GetByIdAsync(Guid nodeId, CancellationToken ct = default)
    {
        using (VariantScope.Use(ContentVariant.Default))
            return await _zoneStore.GetCurrentDraftAsync(nodeId, ct);
    }

    public async Task<ContentZoneItemDTO?> GetItemByNodeIdAsync(Guid itemNodeId, CancellationToken ct = default)
        => await EffectiveItemDraftAsync(itemNodeId, ct);

    /// <summary>
    /// An item's current draft as the write variant sees it: its own, else (an untranslated item while a translation
    /// is edited) the first fallback's that has one (<c>fr</c>, then the default, for <c>fr-ca</c>), as the zone
    /// editor shows it. Saving it starts the item's translation from that draft (the store's first save of a variant).
    /// </summary>
    private async Task<ContentZoneItemDTO?> EffectiveItemDraftAsync(Guid itemNodeId, CancellationToken ct)
    {
        var own = await _itemStore.GetCurrentDraftAsync(itemNodeId, ct);
        if (own != null)
            return own;

        foreach (var fallback in WriteVariantFallbacks)
        {
            using (VariantScope.Use(fallback))
            {
                if (await _itemStore.GetCurrentDraftAsync(itemNodeId, ct) is { } found)
                    return found;
            }
        }

        return null;
    }

    public async Task<ContentZoneItemDTO?> GetItemVersionAsync(Guid versionId, CancellationToken ct = default)
    {
        return await _itemStore.GetVersionAsync(versionId, ct);
    }

    public async Task<bool> DeleteItemVersionAsync(Guid versionId, CancellationToken ct = default)
    {
        var version = await _itemStore.GetVersionAsync(versionId, ct);
        return await Lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.DeleteVersion, ContentRelationRegistry.ContentZoneItemContentType, version?.Version.NodeId),
            c => _itemStore.DeleteVersionAsync(versionId, c),
            _ => false, ct);
    }

    protected override async Task<bool> DeleteSelfAsync(Guid nodeId, CancellationToken ct = default)
    {
        await _service.DeleteZoneAsync(nodeId, ct);
        return true;
    }

    public async Task<ContentZoneItemDTO> AddItemAsync(Guid zoneNodeId, ContentZoneItemDTO item, CancellationToken ct = default)
        => await _service.AddItemAsync(zoneNodeId, item, ct);

    /// <summary>
    /// <see cref="IContentZoneService.UpdateItemAsync(ContentZoneItemDTO, CancellationToken, int?)"/>; an update
    /// that changes a container's view moves its nested content into the new view's zones in the same write.
    /// </summary>
    public async Task<bool> UpdateItemAsync(ContentZoneItemDTO item, CancellationToken ct = default, int? expectedVersionNumber = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        var existing = item.Version?.Node == null ? null : await EffectiveItemDraftAsync(item.Version.Node.Id, ct);
        var remap = existing == null ? null : await PlanSlotRemapAsync(existing, ContentZoneService.MergeUpdate(existing, item), ct);
        return remap == null
            ? await _service.UpdateItemAsync(item, ct, expectedVersionNumber)
            : await _service.UpdateItemAsync(item, remap, expectedVersionNumber, ct);
    }

    public async Task<bool> RemoveItemAsync(Guid itemNodeId, CancellationToken ct = default)
        => await _service.RemoveItemAsync(itemNodeId, ct);

    public async Task<bool> ReorderItemsAsync(Guid zoneNodeId, List<Guid> itemNodeIdsInOrder, CancellationToken ct = default)
        => await _service.ReorderItemsAsync(zoneNodeId, itemNodeIdsInOrder, ct);

    public async Task<(bool Success, string? ErrorMessage)> MoveItemAsync(
        Guid itemNodeId, Guid targetZoneNodeId, int position, CancellationToken ct = default, int? expectedVersionNumber = null)
        => await _service.MoveItemAsync(itemNodeId, targetZoneNodeId, position, ct, expectedVersionNumber);

    public async Task<List<ContentZoneItemDTO>> GetAllItemVersionsAsync(Guid itemNodeId, CancellationToken ct = default)
        => await _itemStore.GetAllVersionsAsync(itemNodeId, ct);

    /// <summary>Starts (or returns) a zone item variant's current draft, copied from its default version.</summary>
    public async Task<ContentWriteResult> CreateItemVariantAsync(
        Guid nodeId, ContentVariant variant, Guid? sourceVersionId = null, CancellationToken ct = default)
        => await _itemStore.CreateVariantAsync(nodeId, variant, sourceVersionId, ct);

    /// <summary>Deletes every version of one zone item variant (never the default or a live one).</summary>
    public Task<ContentWriteResult> DeleteItemVariantAsync(Guid nodeId, ContentVariant variant, CancellationToken ct = default)
        => _itemStore.DeleteVariantAsync(nodeId, variant, ct);

    /// <summary>
    /// Hard-deletes a zone item's node: its owned zones (their content included), its widget route rows and the
    /// item itself. The item's own delete — what removing its last remaining variant runs, so no orphan node with
    /// no version is left behind.
    /// </summary>
    internal Task<bool> DeleteItemNodeAsync(Guid itemNodeId, CancellationToken ct = default)
        => _service.DeleteItemAsync(itemNodeId, ct);

    /// <summary><see cref="IContentZoneService.GetDescendantItemNodeIdsAsync"/>.</summary>
    internal Task<List<Guid>> GetDescendantItemNodeIdsAsync(Guid containerItemNodeId, CancellationToken ct = default)
        => _service.GetDescendantItemNodeIdsAsync(containerItemNodeId, ct);

    /// <summary>The zone's active items as current drafts (what the editor and the next publish see), by position.</summary>
    internal async Task<List<ContentZoneItemDTO>> GetCurrentDraftItemsAsync(Guid zoneNodeId, CancellationToken ct = default)
        => (await _itemStore.FindCurrentDraftsRelatedAsync(ZoneRelations.Zone, zoneNodeId, ct)).Where(i => i.IsActive).ToList();

    /// <summary>One page of every zone item's current draft, removed ones included, newest first (the admin list).</summary>
    internal Task<ContentPage<ContentZoneItemDTO>> GetCurrentDraftItemsPageAsync(int skip, int take, CancellationToken ct = default)
        => _itemStore.GetCurrentDraftsPageAsync(skip, take, ct);

    /// <summary>One page of the zone's items as current drafts, removed ones included, by position (the admin list filtered by zone).</summary>
    internal Task<ContentPage<ContentZoneItemDTO>> GetCurrentDraftItemsInZonePageAsync(Guid zoneNodeId, int skip, int take, CancellationToken ct = default)
        => _itemStore.FindCurrentDraftsRelatedPageAsync(ZoneRelations.Zone, zoneNodeId, skip, take, ct);

    /// <summary>The current drafts of the zones <paramref name="zoneNodeIds"/>. Zones are default-variant content.</summary>
    internal async Task<List<ContentZoneDTO>> GetZonesAsync(IReadOnlyCollection<Guid> zoneNodeIds, CancellationToken ct = default)
    {
        if (zoneNodeIds.Count == 0)
            return [];
        using (VariantScope.Use(ContentVariant.Default))
            return await _zoneStore.FindCurrentDraftsAsync(z => zoneNodeIds.Contains(z.Version.NodeId), ct);
    }

    /// <summary>The zone items that have a published version.</summary>
    internal Task<HashSet<Guid>> GetPublishedItemNodeIdsAsync(CancellationToken ct = default)
        => _itemStore.GetPublishedNodeIdsAsync(ct);

    /// <summary><see cref="IContentZoneService.GetItemsWithUnpublishedChangesAsync"/>.</summary>
    internal Task<HashSet<Guid>> GetItemsWithUnpublishedChangesAsync(IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default)
        => _service.GetItemsWithUnpublishedChangesAsync(itemNodeIds, ct);

    /// <summary><see cref="IContentZoneService.GetZoneOwnerSummariesAsync"/>.</summary>
    internal Task<Dictionary<Guid, ZoneOwnerSummary>> GetZoneOwnerSummariesAsync(IReadOnlyCollection<Guid> zoneNodeIds, CancellationToken ct = default)
        => _service.GetZoneOwnerSummariesAsync(zoneNodeIds, ct);

    public async Task<List<ContentZoneItemDTO>> GetItemsAsync(Guid zoneNodeId, CancellationToken ct = default)
        => await _service.GetItemsAsync(zoneNodeId, ct);

    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await LoadUpsertAsync(id, ToUpsertViewModel, ct);

    /// <summary>The edit form for <paramref name="zone"/>, expecting its own version (a restore replaces the expectation).</summary>
    private static ContentZoneUpsertViewModel ToUpsertViewModel(ContentZoneDTO zone) => new()
    {
        NodeId = zone.Version.Node.Id,
        ExpectedVersionNumber = zone.Version.VersionNumber,
        Title = zone.Version.Title,
        Slug = zone.Version.Slug,
        Name = zone.Name,
        Description = zone.Description,
        IsPublished = zone.Version.State == ContentVersionState.Published,
    };

    public override object CreateEmptyUpsertViewModel() => new ContentZoneUpsertViewModel();

    protected override async Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (ContentZoneUpsertViewModel)model;

        // Zones are created by what owns them (a page, a page layout or a container widget) the first time it
        // renders the slot; a zone created here would belong to nothing, so nothing could render or publish it.
        if (vm.NodeId is not { } nodeId || nodeId == Guid.Empty)
            return new AdminSaveResult(false, CreateRefusedMessage);

        // An edit starts from the current draft, keeping what the form doesn't carry.
        var baseline = await _zoneStore.GetCurrentDraftAsync(nodeId, ct);
        if (baseline == null)
            return new AdminSaveResult(false, "Content zone not found.");

        var zone = baseline with
        {
            Version = baseline.Version with
            {
                Title = vm.Title,
                Slug = vm.Slug ?? string.Empty,
            },
            Name = vm.Name,
            Description = vm.Description,
        };

        return await SaveDraftAsync(zone, vm, "Update failed.", ct);
    }

    public override Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => MapRestoreAsync(historicalId, ToUpsertViewModel, ct);

    internal async Task RegisterWidgetRouteIfRoutableAsync(
        string componentName, Guid itemNodeId, Guid zoneNodeId, bool isActive, CancellationToken ct)
    {
        // A page's zone items are drafts until the page is published; their routes are registered by
        // the page publish cascade so a draft never changes the live route table. A page layout's items
        // register none (a layout has no URL of its own).
        var pageNodeId = await _service.GetParentPageNodeForZoneAsync(zoneNodeId, ct);
        if (pageNodeId.HasValue)
            return;

        // An item of an ownerless zone has no page route to register under; this only clears an inactive item's rows.
        await _routeRegistration.TryRegisterWidgetRoutesAsync(
            componentName, itemNodeId, null, isActive, metadataJson: null, ct);
    }

    /// <summary>
    /// The stored <c>"{Field}@inherit"</c> bindings of <paramref name="json"/>, keyed by the bound relation
    /// property's name; a binding whose field is not a relation property of <paramref name="configType"/> is ignored.
    /// </summary>
    internal static IReadOnlyDictionary<string, InheritBinding> ReadInheritBindings(Type configType, string? json)
    {
        var bindings = new Dictionary<string, InheritBinding>(StringComparer.OrdinalIgnoreCase);
        var stored = InheritBindingJson.Read(json);
        if (stored.Count == 0)
            return bindings;

        foreach (var relation in RelationProperties.Describe(configType))
        {
            var jsonName = relation.Property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? relation.Name;
            if (stored.TryGetValue(jsonName, out var binding))
                bindings[relation.Name] = binding;
        }
        return bindings;
    }

    /// <summary>
    /// Checks and normalizes the payload's inherit bindings (<see cref="WidgetInheritBindingJson.Normalize"/>);
    /// the first step of every zone-item config write.
    /// </summary>
    internal Task<(string Json, IReadOnlyList<string> Errors, IReadOnlyCollection<string> BoundProperties)> NormalizeInheritBindingsAsync(
        string componentName, string? json, IContentTypeRegistry? contentTypes, ContentRelationRegistry? relations, CancellationToken ct)
        => WidgetInheritBindingJson.NormalizeAsync(_registry, contentTypes, relations, componentName, json, ct);

    /// <summary>
    /// Sanitizes the rich-text properties of a zone item's configuration JSON before it is stored
    /// (see <see cref="WidgetConfigurationJson.SanitizeAsync"/>).
    /// </summary>
    internal Task<string> SanitizePropertiesAsync(string componentName, string? json, CancellationToken ct)
        => WidgetConfigurationJson.SanitizeAsync(_registry, componentName, json, ct);

    /// <summary>
    /// Validates the caller's (unstripped) widget configuration for the display mode
    /// <paramref name="metadataJson"/> selects (see <see cref="WidgetConfigurationJson.ValidateAsync"/>);
    /// the fields bound to inherit (<paramref name="requiredExempt"/>) skip the required check.
    /// </summary>
    internal async Task<IReadOnlyList<string>> ValidateWidgetConfigurationAsync(
        string componentName, string? json, string? metadataJson, IReadOnlyCollection<string> requiredExempt, CancellationToken ct)
        => await WidgetConfigurationJson.ValidateAsync(_registry, componentName, json,
            WidgetMetadataJson.EffectiveDisplayMode(metadataJson, await GetWidgetAsync(componentName, ct)), requiredExempt, ct);

    /// <summary>Lifts the configuration type's <c>[ContentRelation]</c> ids out of the stored JSON.</summary>
    internal Task<(string StrippedJson, IReadOnlyList<RelationValue> Relations)> ExtractConfigRelationsAsync(
        string componentName, string? json, CancellationToken ct)
        => WidgetConfigurationJson.ExtractRelationsAsync(_registry, componentName, json, ct);

    /// <summary>
    /// Validates extracted config relations (target existence, type and required) as a field error; the fields
    /// bound to inherit (<paramref name="requiredExempt"/>) skip the required check.
    /// </summary>
    internal async Task<AdminSaveResult?> ValidateConfigRelationsAsync(
        string componentName, IReadOnlyList<RelationValue> relations, IReadOnlyCollection<string> requiredExempt, CancellationToken ct)
    {
        var widget = await GetWidgetAsync(componentName, ct);
        var configType = ResolveType(widget?.ConfigurationTypeName);
        if (configType == null)
            return null;

        var config = Activator.CreateInstance(configType)!;
        RelationProperties.Write(config, relations, ContentRelationRegistry.ConfigPrefix);
        var displayName = widget!.DisplayName ?? componentName;
        return requiredExempt.Count == 0
            ? await RelationBinder.ValidateAsync(config, displayName, ct)
            : await RelationBinder.ValidateAsync(config, displayName, requiredExempt, ct);
    }

    /// <summary>Stores extracted config relations as <c>config.*</c> rows on the item's new version.</summary>
    internal async Task ApplyConfigRelationsAsync(
        ContentVersion version, string componentName, IReadOnlyList<RelationValue> relations, CancellationToken ct)
        => WidgetConfigurationJson.ApplyRelations(
            version, await WidgetConfigurationJson.ResolveConfigurationTypeAsync(_registry, componentName, ct), relations);

    /// <summary>The stored configuration JSON with the item's relation values written back in.</summary>
    internal async Task<string> HydratePropertiesJsonAsync(
        string componentName, string? json, IEnumerable<ContentRelation> relations, CancellationToken ct)
        => WidgetConfigurationJson.HydrateRelations(
            await WidgetConfigurationJson.ResolveConfigurationTypeAsync(_registry, componentName, ct), json, relations);

    internal static Type? ResolveType(string? typeName) => WidgetConfigurationJson.ResolveType(typeName);
}
