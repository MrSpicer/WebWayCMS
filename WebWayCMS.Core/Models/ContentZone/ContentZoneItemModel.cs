using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.PageHistory;
using WebWayCMS.Models.PageLayout;
using WebWayCMS.Models.Shared;
using WebWayCMS.Security;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentZone;

/// <summary>
/// Admin and MCP handler for content zone items (key <c>contentzoneitems</c>): a top-level content type
/// whose items sit in a zone through the ordered containment <see cref="ZoneRelations.Zone"/>. Every
/// write goes through <see cref="ContentZoneModel"/> / <see cref="IContentZoneService"/>, so page-draft
/// semantics, page history, slot remap and config sanitize/extract all apply. Removing an item is never a
/// delete: it saves an inactive version.
/// </summary>
public sealed class ContentZoneItemModel : IAdminCrudHandler
{
    private readonly ContentZoneModel _model;
    private readonly IServiceProvider? _services;
    private readonly IContentVariantScope _variantScope;

    /// <param name="model">The zone model every write goes through.</param>
    /// <param name="services">
    /// Resolves the content type and relation registries an inherit binding is checked against, lazily: the
    /// relation registry is built from every admin handler, this one included.
    /// </param>
    public ContentZoneItemModel(ContentZoneModel model, IServiceProvider? services = null, IContentVariantScope? variantScope = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _services = services;
        _variantScope = variantScope ?? new ContentVariantScope();
    }

    /// <summary>The variant whose versions the history shows (the write variant), else default.</summary>
    private ContentVariant Variant => _variantScope.Current;

    /// <summary>
    /// <see cref="ContentZoneModel.NormalizeInheritBindingsAsync"/> against the registries; a refused binding is a
    /// field error on the configuration.
    /// </summary>
    private async Task<(string Json, AdminSaveResult? Error, IReadOnlyCollection<string> Bound)> NormalizeInheritBindingsAsync(
        string componentName, string? json, CancellationToken ct)
    {
        var (normalized, errors, bound) = await _model.NormalizeInheritBindingsAsync(
            componentName, json,
            _services?.GetService<IContentTypeRegistry>(),
            _services?.GetService<ContentRelationRegistry>(),
            ct);
        return errors.Count == 0
            ? (normalized, null, bound)
            : (normalized, new AdminSaveResult(false, string.Join(" ", errors), nameof(ContentZoneItemUpsertViewModel.ComponentPropertiesJson)), bound);
    }

    public string ContentType => ContentRelationRegistry.ContentZoneItemContentType;
    public string DisplayName => "Content Zone Item";
    public string[]? WriteRoles => null;

    /// <summary>An item goes live with its page's publish (or at once in a global zone), never on its own.</summary>
    public bool SupportsPublishing => false;

    public string IndexViewPath => "~/Views/AdminContentZone/ContentZoneItems.cshtml";
    public string UpsertViewPath => "~/Views/AdminContentZone/ContentZoneItemUpsert.cshtml";

    public bool HasSecondaryApiList => false;
    public IAdminRegistryHandler? RegistryHandler => null;
    public bool SupportsVersionHistory => true;

    /// <summary>The query key that names the zone to list (the relation property, as a "New" link sets it).</summary>
    public const string ZoneQueryKey = nameof(ContentZoneItemUpsertViewModel.ContentZoneNodeId);

    /// <summary>The first page of every zone item (<see cref="GetIndexViewModelAsync(IQueryCollection, CancellationToken)"/>).</summary>
    public Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(QueryCollection.Empty, ct);

    /// <summary>
    /// One page of the zone items' current drafts (removed ones included, so they can be edited or restored), with
    /// their zone, slot, owner and publish state: every item newest first, or only the named zone's by position when
    /// the query names an existing one. Within the page, rows are grouped by owner, slot and position.
    /// </summary>
    public async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var key = query.Keys.FirstOrDefault(k => string.Equals(k, ZoneQueryKey, StringComparison.OrdinalIgnoreCase));
        var zone = key != null && Guid.TryParse(query[key].FirstOrDefault(), out var zoneNodeId)
            ? await _model.GetByIdAsync(zoneNodeId, ct)
            : null;

        var (skip, take) = ListPaging.FromQuery(query);
        var page = zone != null
            ? await _model.GetCurrentDraftItemsInZonePageAsync(zone.Version.Node.Id, skip, take, ct)
            : await _model.GetCurrentDraftItemsPageAsync(skip, take, ct);
        var items = page.Items;
        var zones = zone != null
            ? new Dictionary<Guid, ContentZoneDTO> { [zone.Version.Node.Id] = zone }
            : (await _model.GetZonesAsync(items.Select(i => i.ContentZoneNodeId).Distinct().ToList(), ct)).ToDictionary(z => z.Version.Node.Id);
        var owners = await _model.GetZoneOwnerSummariesAsync(items.Select(i => i.ContentZoneNodeId).Distinct().ToList(), ct);
        var published = await _model.GetPublishedItemNodeIdsAsync(ct);
        // By content, as the Pages list: a draft left equal to what is live (a discard, a revert) is not pending.
        var pending = await _model.GetItemsWithUnpublishedChangesAsync(items.Select(i => i.Version.Node.Id).ToList(), ct);

        // A container owner is labelled like any item: from the list when it is in it, else loaded.
        var labels = items.ToDictionary(i => i.Version.Node.Id, ContentZoneModel.ItemLabel);
        foreach (var ownerId in owners.Values
                     .Where(o => o.OwnerContentTypeKey == ZoneRelations.ItemContentType && !labels.ContainsKey(o.OwnerNodeId))
                     .Select(o => o.OwnerNodeId)
                     .Distinct()
                     .ToList())
        {
            var owner = await _model.GetItemByNodeIdAsync(ownerId, ct);
            labels[ownerId] = owner != null ? ContentZoneModel.ItemLabel(owner) : string.Empty;
        }

        var rows = items.Select(i =>
            {
                var nodeId = i.Version.Node.Id;
                var owner = owners.GetValueOrDefault(i.ContentZoneNodeId);
                var kind = OwnerKind(owner?.OwnerContentTypeKey);
                var isLive = i.Version.State == ContentVersionState.Published;
                return new ContentZoneItemRowViewModel
                {
                    Id = nodeId,
                    Label = labels[nodeId],
                    ComponentName = i.ComponentName,
                    ZoneId = i.ContentZoneNodeId,
                    ZoneName = zones.GetValueOrDefault(i.ContentZoneNodeId)?.Name ?? string.Empty,
                    SlotName = owner?.SlotName ?? string.Empty,
                    OwnerKind = kind,
                    OwnerNodeId = kind == ZoneItemOwnerKind.None ? null : owner!.OwnerNodeId,
                    OwnerTitle = kind == ZoneItemOwnerKind.Item ? labels[owner!.OwnerNodeId] : owner?.OwnerTitle ?? string.Empty,
                    Ordinal = i.Ordinal,
                    IsActive = i.IsActive,
                    IsPublished = isLive || published.Contains(nodeId),
                    HasPendingChanges = pending.Contains(nodeId),
                    ModifiedUtc = i.Version.CreatedUtc,
                    VersionNumber = i.Version.VersionNumber,
                };
            })
            .OrderBy(r => r.OwnerTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.OwnerNodeId)
            .ThenBy(r => r.SlotName, StringComparer.Ordinal)
            .ThenBy(r => r.ZoneId)
            .ThenBy(r => r.Ordinal)
            .ToList();

        return new ContentZoneItemsIndexViewModel
        {
            ZoneId = zone?.Version.Node.Id ?? Guid.Empty,
            ZoneName = zone?.Name ?? string.Empty,
            ZoneDescription = zone?.Description ?? string.Empty,
            Items = rows,
            Paging = ListPaging.Of(page),
        };
    }

    /// <summary>The owner kind for a zone owner's content type key (null: no owner, or a vanished one).</summary>
    private static ZoneItemOwnerKind OwnerKind(string? ownerContentTypeKey) => ownerContentTypeKey switch
    {
        null => ZoneItemOwnerKind.None,
        ZoneRelations.ItemContentType => ZoneItemOwnerKind.Item,
        PageLayoutModel.ContentTypeKey => ZoneItemOwnerKind.PageLayout,
        _ => ZoneItemOwnerKind.Page,
    };

    /// <summary>
    /// The item's form, or an empty one for a create (the admin controller preselects the zone from the
    /// query); null when the item does not exist.
    /// </summary>
    public async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
    {
        if (id == null || id == Guid.Empty)
            return new ContentZoneItemUpsertViewModel();

        var item = await _model.GetItemByNodeIdAsync(id.Value, ct);
        if (item == null) return null;
        var zone = await _model.GetByIdAsync(item.ContentZoneNodeId, ct);
        return new ContentZoneItemUpsertViewModel
        {
            NodeId = item.Version.Node.Id,
            ContentZoneNodeId = item.ContentZoneNodeId,
            ZoneName = zone?.Name,
            ExpectedVersionNumber = item.Version.VersionNumber,
            ComponentName = item.ComponentName,
            ComponentPropertiesJson = await _model.HydratePropertiesJsonAsync(
                item.ComponentName, item.ComponentPropertiesJson, item.Version.EffectiveRelations(), ct),
            MetadataJson = item.MetadataJson,
            IsActive = item.IsActive,
        };
    }

    public object CreateEmptyUpsertViewModel() => new ContentZoneItemUpsertViewModel();

    /// <summary>
    /// Whether <paramref name="zoneNodeId"/> is an existing zone. Zones are owned by the default variant (their node
    /// and owner relation do not vary), so a zone item added while editing a translation checks the default variant's
    /// row: the draft read in a non-default write scope has no fallback.
    /// </summary>
    private async Task<bool> ZoneExistsAsync(Guid zoneNodeId, CancellationToken ct)
    {
        if (zoneNodeId == Guid.Empty)
            return false;
        if (await _model.GetByIdAsync(zoneNodeId, ct) != null)
            return true;
        if (Variant == ContentVariant.Default)
            return false;

        using (_variantScope.Use(ContentVariant.Default))
            return await _model.GetByIdAsync(zoneNodeId, ct) != null;
    }

    public async Task<AdminSaveResult> SaveUpsertAsync(object model, CancellationToken ct = default)
    {
        var vm = (ContentZoneItemUpsertViewModel)model;

        var validation = ModelValidator.Validate(vm);
        if (validation != null)
            return validation;

        // Loaded up front for the stored display mode; a missing item is reported after metadata
        // validation, keeping validation errors ahead of "not found".
        var isCreate = vm.NodeId == null || vm.NodeId == Guid.Empty;

        // In a translation an untranslated item reads as the default's current draft (the form started from it), and
        // its first save starts the item's version in the translation inside the store's save, checked against that
        // default draft's version: a save refused here never leaves a half-started translation behind.
        var existing = isCreate ? null : await _model.GetItemByNodeIdAsync(vm.NodeId!.Value, ct);

        // Null/empty metadata means "not supplied": a create stores "{}" and an update keeps the
        // existing value. Supplied metadata is validated and stored in canonical form; an item that
        // already stores List keeps it even if its widget has since dropped list support.
        string? metadataJson = null;
        if (!string.IsNullOrWhiteSpace(vm.MetadataJson))
        {
            var metadataError = WidgetMetadataJson.Normalize(
                vm.MetadataJson,
                await _model.GetWidgetAsync(vm.ComponentName, ct),
                WidgetMetadataJson.StoresList(existing?.MetadataJson),
                out metadataJson);
            if (metadataError != null)
                return metadataError;
        }

        if (isCreate)
        {
            if (await ZoneExistsAsync(vm.ContentZoneNodeId, ct) == false)
                return new AdminSaveResult(false, "Choose the content zone this item belongs to.", nameof(vm.ContentZoneNodeId));

            // Inherit bindings first: a bound field's own id is dropped, and it is exempt from the required checks.
            var (configJson, bindingError, bound) = await NormalizeInheritBindingsAsync(vm.ComponentName, vm.ComponentPropertiesJson, ct);
            if (bindingError != null)
                return bindingError;

            var (strippedJson, relations) = await _model.ExtractConfigRelationsAsync(vm.ComponentName, configJson, ct);
            var relationError = await _model.ValidateConfigRelationsAsync(vm.ComponentName, relations, bound, ct);
            if (relationError != null)
                return relationError;

            // Validated before the relation ids are stripped, so a required relation field counts as set.
            var configErrors = await _model.ValidateWidgetConfigurationAsync(vm.ComponentName, configJson, metadataJson, bound, ct);
            if (configErrors.Count > 0)
                return new AdminSaveResult(false, string.Join(" ", configErrors), nameof(vm.ComponentPropertiesJson));

            // Placed at ordinal 0, which AddItemAsync turns into last in the zone.
            var newItem = new ContentZoneItemDTO
            {
                ComponentName = vm.ComponentName,
                ComponentPropertiesJson = await _model.SanitizePropertiesAsync(vm.ComponentName, strippedJson, ct),
                MetadataJson = metadataJson,
                IsActive = vm.IsActive,
            };
            await _model.ApplyConfigRelationsAsync(newItem.Version, newItem.ComponentName, relations, ct);
            ZoneRelations.Place(newItem.Version, vm.ContentZoneNodeId, 0);
            var lengthError = WidgetConfigurationJson.LengthError(
                newItem.ComponentPropertiesJson, $"{vm.ComponentName} configuration");
            if (lengthError != null)
                return new AdminSaveResult(false, lengthError, nameof(vm.ComponentPropertiesJson));
            var createdItem = await _model.AddItemAsync(vm.ContentZoneNodeId, newItem, ct);
            await _model.RegisterWidgetRouteIfRoutableAsync(
                createdItem.ComponentName, createdItem.Version.Node!.Id, vm.ContentZoneNodeId,
                createdItem.IsActive, ct);
            return new AdminSaveResult(true, NodeId: createdItem.Version.Node!.Id);
        }

        if (existing == null)
            return new AdminSaveResult(false, "Content zone item not found.");

        // The caller's view of the item: an edit made since it was loaded is never silently overwritten. An item
        // shown through its fallback starts this variant, so only its own draft counts.
        if (VariantVersionCheck.IsStale(existing.Version, vm.ExpectedVersionNumber, Variant))
            return new AdminSaveResult(false, ContentStore<ContentZoneItemDTO>.StaleVersionMessage);

        var (updateConfigJson, updateBindingError, updateBound) = await NormalizeInheritBindingsAsync(vm.ComponentName, vm.ComponentPropertiesJson, ct);
        if (updateBindingError != null)
            return updateBindingError;

        var (updateStrippedJson, updateRelations) = await _model.ExtractConfigRelationsAsync(vm.ComponentName, updateConfigJson, ct);
        var updateRelationError = await _model.ValidateConfigRelationsAsync(vm.ComponentName, updateRelations, updateBound, ct);
        if (updateRelationError != null)
            return updateRelationError;

        var updateConfigErrors = await _model.ValidateWidgetConfigurationAsync(
            vm.ComponentName, updateConfigJson, metadataJson ?? existing.MetadataJson, updateBound, ct);
        if (updateConfigErrors.Count > 0)
            return new AdminSaveResult(false, string.Join(" ", updateConfigErrors), nameof(vm.ComponentPropertiesJson));

        var updated = existing with
        {
            ComponentName = vm.ComponentName,
            ComponentPropertiesJson = await _model.SanitizePropertiesAsync(vm.ComponentName, updateStrippedJson, ct),
            // Not supplied: keep the existing metadata so a content-config save never wipes the
            // per-item metadata dialog's values.
            MetadataJson = metadataJson ?? existing.MetadataJson,
            IsActive = vm.IsActive,
        };
        await _model.ApplyConfigRelationsAsync(updated.Version, updated.ComponentName, updateRelations, ct);
        var updateLengthError = WidgetConfigurationJson.LengthError(
            updated.ComponentPropertiesJson, $"{updated.ComponentName} configuration");
        if (updateLengthError != null)
            return new AdminSaveResult(false, updateLengthError, nameof(vm.ComponentPropertiesJson));
        var ok = await _model.UpdateItemAsync(updated, ct, vm.ExpectedVersionNumber);
        if (!ok)
        {
            // With an expected version, a rejection past the pre-check is a concurrent write the store caught.
            return new AdminSaveResult(false, vm.ExpectedVersionNumber.HasValue
                ? ContentStore<ContentZoneItemDTO>.StaleVersionMessage
                : "Update failed.");
        }

        await _model.RegisterWidgetRouteIfRoutableAsync(
            updated.ComponentName, existing.Version.Node.Id, existing.ContentZoneNodeId,
            updated.IsActive, ct);
        return new AdminSaveResult(true, NodeId: existing.Version.Node.Id);
    }

    /// <summary>Removes the item: an inactive version (a draft on a page), never a delete.</summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var item = await _model.GetItemByNodeIdAsync(id, ct);
        if (item != null)
        {
            await _model.RegisterWidgetRouteIfRoutableAsync(
                item.ComponentName, item.Version.Node.Id, item.ContentZoneNodeId,
                false, ct);
        }
        return await _model.RemoveItemAsync(id, ct);
    }

    /// <summary>A delete removes the item (an inactive version) in the selected variant; it never deletes a variant.</summary>
    public bool DeleteRemovesItem => true;

    public async Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> TryDeleteAsync(Guid id, CancellationToken ct = default)
        => await DeleteAsync(id, ct)
            ? (true, null, 0)
            : (false, IContentZoneService.ItemNotFoundMessage, 0);

    public Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default)
        => Task.FromResult(Enumerable.Empty<object>());

    public Task<IEnumerable<object>> GetSecondaryApiListAsync(string key, CancellationToken ct = default)
        => Task.FromResult(Enumerable.Empty<object>());

    // ─── containment: the items of a zone ──────────────────────────────────────

    public async Task<IReadOnlyList<RelatedChild>> GetRelatedChildrenAsync(string relationName, Guid parentNodeId, CancellationToken ct = default)
    {
        if (relationName != ZoneRelations.Zone)
            return [];

        var items = await _model.GetCurrentDraftItemsAsync(parentNodeId, ct);
        return items
            .Select(i => new RelatedChild(i.Version.Node.Id, ContentZoneModel.ItemLabel(i), i.Version.State, i.Ordinal))
            .ToList();
    }

    public async Task<(bool Success, string? ErrorMessage)> ReorderRelatedAsync(
        string relationName, Guid parentNodeId, IReadOnlyList<Guid> orderedNodeIds, CancellationToken ct = default)
    {
        if (relationName != ZoneRelations.Zone)
            return (false, IAdminCrudHandler.ReorderNotSupportedMessage);
        return await _model.ReorderItemsAsync(parentNodeId, orderedNodeIds.ToList(), ct)
            ? (true, null)
            : (false, "Failed to reorder the items.");
    }

    /// <summary>
    /// A move to another zone of the same page (or a reorder within the zone), checked against the item's
    /// version as the caller read it; a draft until the page is published.
    /// </summary>
    public async Task<(bool Success, string? ErrorMessage)> MoveRelatedAsync(
        string relationName, Guid childNodeId, Guid targetParentNodeId, int? position, int? expectedVersionNumber,
        CancellationToken ct = default)
    {
        if (relationName != ZoneRelations.Zone)
            return (false, IAdminCrudHandler.MoveNotSupportedMessage);
        return await _model.MoveItemAsync(childNodeId, targetParentNodeId, position ?? int.MaxValue, ct, expectedVersionNumber);
    }

    /// <summary>Starts a translated (or segmented) zone item from the default variant's current draft.</summary>
    public async Task<AdminSaveResult> CreateVariantAsync(
        Guid nodeId, string culture, string segment, Guid? sourceVersionId = null, CancellationToken ct = default)
        => AdminSaveResult.FromWrite(
            await _model.CreateItemVariantAsync(nodeId, new ContentVariant(culture, segment), sourceVersionId, ct));

    /// <summary>
    /// Deletes a zone item variant (never the default or a live one). Deleting the item's last remaining variant
    /// removes the item itself — its owned zones, its widget routes and its node — instead of leaving behind a node
    /// with no version that the admin can no longer see; detecting it first means a failure changes nothing.
    /// </summary>
    public async Task<AdminSaveResult> DeleteVariantAsync(
        Guid nodeId, string culture, string segment, CancellationToken ct = default)
    {
        var variant = new ContentVariant(culture, segment);
        if (variant == ContentVariant.Default)
            return new AdminSaveResult(false, ContentStore<ContentZoneItemDTO>.DefaultVariantDeleteMessage);

        var versions = await _model.GetAllItemVersionsAsync(nodeId, ct);
        var inVariant = versions
            .Where(v => new ContentVariant(v.Version.Culture, v.Version.Segment) == variant)
            .ToList();
        if (inVariant.Count == 0)
            return new AdminSaveResult(false, ContentStore<ContentZoneItemDTO>.VariantNotFoundMessage);
        if (inVariant.Any(v => v.Version.State == ContentVersionState.Published))
            return new AdminSaveResult(false, ContentStore<ContentZoneItemDTO>.LiveVariantDeleteMessage);

        if (inVariant.Count == versions.Count)
            return await _model.DeleteItemNodeAsync(nodeId, ct)
                ? new AdminSaveResult(true, IAdminCrudHandler.LastVariantDeletedMessage)
                : new AdminSaveResult(false, IContentZoneService.ItemNotFoundMessage);

        var result = await _model.DeleteItemVariantAsync(nodeId, variant, ct);
        return result.Success
            ? new AdminSaveResult(true)
            : new AdminSaveResult(false, result.ErrorMessage ?? ContentStore<ContentZoneItemDTO>.VariantDeleteFailedMessage);
    }

    /// <summary>The zone item's variants, grouped from every version it has.</summary>
    public async Task<IReadOnlyList<ContentVariantSummary>> GetVariantsAsync(Guid nodeId, CancellationToken ct = default)
    {
        var versions = await _model.GetAllItemVersionsAsync(nodeId, ct);
        return versions
            .GroupBy(v => new ContentVariant(v.Version.Culture, v.Version.Segment))
            .Select(group =>
            {
                var current = group.FirstOrDefault(v => v.Version.IsCurrentDraft)?.Version;
                return new ContentVariantSummary(
                    group.Key.Culture,
                    group.Key.Segment,
                    group.Any(v => v.Version.State == ContentVersionState.Published),
                    current?.State == ContentVersionState.Draft,
                    current?.VersionNumber);
            })
            .OrderByDescending(v => v.IsDefault)
            .ThenBy(v => v.Culture, StringComparer.OrdinalIgnoreCase)
            .ThenBy(v => v.Segment, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // ─── version history ────────────────────────────────────────────────────────

    /// <summary>
    /// The item's versions. A container's page also lists every version of every widget inside it (nested
    /// containers included), newest first, each row labelled with its widget and restorable on its own.
    /// </summary>
    public async Task<VersionHistoryViewModel?> GetVersionHistoryViewModelAsync(Guid nodeId, CancellationToken ct = default)
    {
        var versions = InBestVariant(await _model.GetAllItemVersionsAsync(nodeId, ct));
        if (!versions.Any()) return null;

        var title = ItemTitle(versions.First());
        var rows = VersionRows(versions, $"{title} (this container)");
        foreach (var descendantId in await _model.GetDescendantItemNodeIdsAsync(nodeId, ct))
        {
            var nested = InBestVariant(await _model.GetAllItemVersionsAsync(descendantId, ct));
            if (nested.Count > 0)
                rows.AddRange(VersionRows(nested, ItemTitle(nested.First())));
        }

        var current = versions.FirstOrDefault(v => v.Version.IsCurrentDraft) ?? versions.First();
        var isCombined = rows.Count > versions.Count;
        return new VersionHistoryViewModel
        {
            ContentType = ContentType,
            NodeId = nodeId,
            ItemTitle = title,
            BackUrl = $"/wadmin/{ContentType}?{ZoneQueryKey}={current.ContentZoneNodeId}",
            CurrentVersionNumber = versions.FirstOrDefault(v => v.Version.IsCurrentDraft)?.Version.VersionNumber,
            IsCombined = isCombined,
            Versions = isCombined
                ? rows.OrderByDescending(r => r.ModificationDate).ThenByDescending(r => r.Version).ToList()
                : rows
        };
    }

    private List<ContentZoneItemDTO> InBestVariant(List<ContentZoneItemDTO> versions)
    {
        foreach (var variant in _model.HistoryVariantChain)
        {
            var matching = versions
                .Where(v => v.Version.Culture == variant.Culture && v.Version.Segment == variant.Segment)
                .ToList();
            if (matching.Count > 0)
                return matching;
        }
        return [];
    }

    /// <summary>One widget's history rows; latest and current version are per widget.</summary>
    private static List<VersionItemViewModel> VersionRows(List<ContentZoneItemDTO> versions, string widgetLabel)
    {
        var maxVersion = versions.Max(v => v.Version.VersionNumber);
        var currentVersion = versions.FirstOrDefault(v => v.Version.IsCurrentDraft)?.Version.VersionNumber;
        return versions.Select(v => VersionItemViewModel.From(v, maxVersion, v.ComponentName, widgetLabel, currentVersion)).ToList();
    }

    /// <summary>
    /// The history page's heading: the version title, else (zone items saved by the editor carry none)
    /// the widget's admin label, else its component name.
    /// </summary>
    private static string ItemTitle(ContentZoneItemDTO item)
        => !string.IsNullOrWhiteSpace(item.Version.Title) ? item.Version.Title
         : ContentZoneModel.ItemLabel(item);

    public async Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
    {
        var historical = await _model.GetItemVersionAsync(historicalId, ct);
        if (historical == null) return null;
        var current = await _model.GetItemByNodeIdAsync(historical.Version.Node.Id, ct);
        if (current == null) return null;
        return new ContentZoneItemUpsertViewModel
        {
            NodeId = historical.Version.Node.Id,
            ContentZoneNodeId = historical.ContentZoneNodeId,
            ExpectedVersionNumber = current.Version.VersionNumber,
            ComponentName = historical.ComponentName,
            ComponentPropertiesJson = await _model.HydratePropertiesJsonAsync(
                historical.ComponentName, historical.ComponentPropertiesJson, historical.Version.EffectiveRelations(), ct),
            MetadataJson = WidgetMetadataJson.Restorable(
                historical.MetadataJson, await _model.GetWidgetAsync(historical.ComponentName, ct), current.MetadataJson),
            IsActive = historical.IsActive,
        };
    }

    public Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, CancellationToken ct = default)
        => RestoreVersionAsync(versionId, null, ct);

    /// <summary>
    /// One-step restore: the version's content, metadata (List→Single where the widget no longer
    /// supports lists), active state, zone and ordinal, as a draft until the page publishes. A
    /// global-zone item goes live now, so its widget routes follow.
    /// </summary>
    public async Task<AdminSaveResult> RestoreVersionAsync(Guid versionId, int? expectedVersionNumber, CancellationToken ct = default)
    {
        var historical = await _model.GetItemVersionAsync(versionId, ct);
        if (historical == null)
            return new AdminSaveResult(false, IAdminCrudHandler.VersionNotFoundMessage);

        var nodeId = historical.Version.Node.Id;
        var current = await _model.GetItemByNodeIdAsync(nodeId, ct);
        if (current == null)
            return new AdminSaveResult(false, IContentZoneService.ItemNotFoundMessage);

        var metadataJson = WidgetMetadataJson.Restorable(
            historical.MetadataJson, await _model.GetWidgetAsync(historical.ComponentName, ct), current.MetadataJson);
        var (success, error) = await _model.RestoreItemVersionAsync(versionId, metadataJson, expectedVersionNumber, ct);
        if (!success)
            return new AdminSaveResult(false, error);

        await _model.RegisterWidgetRouteIfRoutableAsync(
            historical.ComponentName, nodeId, historical.ContentZoneNodeId, historical.IsActive, ct);
        return new AdminSaveResult(true, NodeId: nodeId);
    }

    public async Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default)
        => (await TryDeleteVersionAsync(id, ct)).Success;

    /// <summary>A version a page-history entry captured cannot be deleted while that entry exists.</summary>
    public async Task<(bool Success, string? ErrorMessage)> TryDeleteVersionAsync(Guid id, CancellationToken ct = default)
    {
        var entries = await _model.PageHistory.GetSnapshotsReferencingVersionAsync(id, ct);
        if (entries.Count > 0)
            return (false, PageHistoryMessages.VersionInHistory(entries[0]));

        return await _model.DeleteItemVersionAsync(id, ct)
            ? (true, null)
            : (false, IAdminCrudHandler.VersionNotDeletedMessage);
    }
}
