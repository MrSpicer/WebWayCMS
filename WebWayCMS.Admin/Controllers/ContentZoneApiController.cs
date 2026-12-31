using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Controllers.Api;

/// <summary>
/// API controller for content zone operations.
/// Used by the inline edit mode to add/update/delete zone items.
/// </summary>
[ApiController]
[Route("api/contentzones")]
[RequirePermission(KernelPermissions.UseAdmin)]
public class ContentZoneApiController : ControllerBase
{
    private static readonly Serilog.ILogger Logger = Serilog.Log.ForContext<ContentZoneApiController>();

    private readonly IContentZoneService _service;
    private readonly IContentZoneModel _model;
    private readonly IRouteRegistrationService _routeRegistration;
    private readonly IWidgetRegistry _widgetRegistry;
    private readonly IRelationBinder _relationBinder;
    private readonly IContentTypeRegistry? _contentTypes;
    private readonly ContentRelationRegistry? _relations;
    private readonly IContentVariantScope _variantScope;
    private readonly IItemPermissions? _items;
    private readonly IContentFieldGuard? _fieldGuard;
    private readonly IContentFieldAccess? _fieldAccess;

    private const string ItemType = ZoneItemComponentDescriber.ItemContentType;

    public ContentZoneApiController(
        IContentZoneService service,
        IContentZoneModel model,
        IRouteRegistrationService routeRegistration,
        IWidgetRegistry widgetRegistry,
        IRelationBinder relationBinder,
        IContentTypeRegistry? contentTypes = null,
        ContentRelationRegistry? relations = null,
        IContentVariantScope? variantScope = null,
        IItemPermissions? items = null,
        IContentFieldGuard? fieldGuard = null,
        IContentFieldAccess? fieldAccess = null)
    {
        // The read check and the field rules on widget settings; null (unit tests) checks none.
        _items = items;
        _fieldGuard = fieldGuard;
        _fieldAccess = fieldAccess;
        _variantScope = variantScope ?? new ContentVariantScope();
        // The registries an inherit binding is checked against (WidgetInheritBindingJson.Normalize).
        _contentTypes = contentTypes;
        _relations = relations;
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _routeRegistration = routeRegistration ?? throw new ArgumentNullException(nameof(routeRegistration));
        _widgetRegistry = widgetRegistry ?? throw new ArgumentNullException(nameof(widgetRegistry));
        _relationBinder = relationBinder ?? throw new ArgumentNullException(nameof(relationBinder));
    }

    /// <summary>
    /// Add or update a content zone item. The zone is named by id, or by its owner and slot
    /// (ParentPageNodeId + SlotName: a page's or page layout's zone, created on demand).
    /// </summary>
    [HttpPost("items")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveItem([FromBody] SaveItemRequest request, CancellationToken ct)
    {
        if (request == null)
            return BadRequest(new { error = "Request body is required." });

        if (string.IsNullOrWhiteSpace(request.ComponentName))
            return BadRequest(new { error = "Component name is required." });

        // Metadata is only taken on create (the Add Widget modal's Single/List choice); updates
        // keep the stored metadata, which the settings dialog edits through its own endpoint.
        string? createMetadataJson = null;
        if (!string.IsNullOrWhiteSpace(request.MetadataJson))
        {
            var metadataError = WidgetMetadataJson.Normalize(
                request.MetadataJson, await _widgetRegistry.GetByNameAsync(request.ComponentName, ct), out createMetadataJson);
            if (metadataError != null)
                return BadRequest(new { error = metadataError.ErrorMessage });
        }

        // The widget settings the user may not view were never sent to them: an update keeps their stored values.
        if (_fieldAccess != null && request.ItemId is { } editedId && editedId != Guid.Empty
            && await _service.GetItemByNodeIdAsync(editedId, ct) is { } stored)
            request.ComponentPropertiesJson = await _fieldAccess.KeepHiddenSettingsAsync(
                ItemType, editedId, stored, request.ComponentName, request.ComponentPropertiesJson, ct);

        // Inherit bindings first ("{Field}@inherit"): a bound field's own id is dropped, and the field is exempt
        // from the required checks (its value is resolved from the item's ancestors at render time).
        var (configJson, bindingErrors, bound) = await WidgetInheritBindingJson.NormalizeAsync(
            _widgetRegistry, _contentTypes, _relations, request.ComponentName, request.ComponentPropertiesJson, ct);
        if (bindingErrors.Count > 0)
            return BadRequest(new { error = string.Join(" ", bindingErrors) });
        request.ComponentPropertiesJson = configJson;

        // Relation ids move out of the config JSON and onto the item's version as config.* rows; the
        // binder validates them (target exists as the declared type, Required) before anything is written.
        var configType = await WidgetConfigurationJson.ResolveConfigurationTypeAsync(_widgetRegistry, request.ComponentName, ct);
        var (strippedJson, relations) = WidgetConfigurationJson.ExtractRelations(configType, request.ComponentPropertiesJson);
        var relationError = await ValidateConfigRelationsAsync(configType, relations, request.ComponentName, bound, ct);
        if (relationError != null)
            return BadRequest(new { error = relationError.ErrorMessage, field = relationError.ErrorField });

        // Rich-text config fields are rendered with @Html.Raw, so the payload is sanitized here like
        // every other zone-item write path (the child handler does the same).
        var propertiesJson = await WidgetConfigurationJson.SanitizeAsync(_widgetRegistry, request.ComponentName, strippedJson, ct);
        var lengthError = WidgetConfigurationJson.LengthError(
            propertiesJson, $"{request.ComponentName} configuration");
        if (lengthError != null)
            return BadRequest(new { error = lengthError });

        using var refusal = LifecycleRefusalScope.Begin();
        try
        {
            // Get or create the zone
            Guid zoneNodeId;
            if (request.ZoneId.HasValue && request.ZoneId.Value != Guid.Empty)
            {
                zoneNodeId = request.ZoneId.Value;
            }
            else
            {
                // Prefer assignment-based lookup if context is provided
                if (request.ParentPageNodeId.HasValue && !string.IsNullOrWhiteSpace(request.SlotName))
                {
                    var (zone, _) = await _service.GetOrCreateByPageSlotAsync(request.ParentPageNodeId.Value, request.SlotName, ct);
                    zoneNodeId = zone.Version.Node.Id;
                }
                else
                {
                    // Every zone belongs to a page, page layout or container widget: there is no zone by name.
                    zoneNodeId = Guid.Empty;
                }
            }

            if (zoneNodeId == Guid.Empty)
                return BadRequest(new { error = "Could not resolve the content zone." });

            // Create or update the item
            if (request.ItemId.HasValue && request.ItemId.Value != Guid.Empty)
            {
                var existingItem = await _service.GetItemByNodeIdAsync(request.ItemId.Value, ct);
                if (existingItem == null)
                    return ItemNotFound();

                // Reject up front so the client gets the friendly message, not "item not found".
                if (StaleCheck(existingItem, request.ExpectedVersionNumber) is { } stale)
                    return stale;

                if (await ConfigurationErrorAsync(request, existingItem.MetadataJson, bound, ct) is { } updateConfigError)
                    return updateConfigError;

                // Update existing item — the service keeps the stored zone and ordinal
                var item = new ContentZoneItemDTO
                {
                    Version = new ContentVersion { Node = new ContentNode { Id = request.ItemId.Value } },
                    ComponentName = request.ComponentName,
                    ComponentPropertiesJson = propertiesJson,
                    IsActive = true
                };
                // The relation writes ride on the item passed to the update: the service merges them onto
                // the version it reloads (ContentZoneService.MergeUpdate).
                WidgetConfigurationJson.ApplyRelations(item.Version, configType, relations);
                if (await SettingsRefusalAsync(request.ItemId, existingItem, ContentZoneService.MergeUpdate(existingItem, item), ct) is { } updateRefused)
                    return updateRefused;

                // Through the model, so a container's view change carries its nested content along.
                var updated = await _model.UpdateItemAsync(item, ct, request.ExpectedVersionNumber);
                if (!updated)
                    return Refused(refusal) ?? ItemWriteFailed(request.ExpectedVersionNumber);

                var routeError = await RegisterOwnerlessWidgetRoutesAsync(
                    item.ComponentName, existingItem.Version.Node.Id, zoneNodeId, request.ParentPageNodeId, item.IsActive, ct);
                if (routeError != null)
                    return routeError;

                return Ok(new { success = true, itemId = request.ItemId.Value, zoneId = zoneNodeId });
            }
            else
            {
                if (await ConfigurationErrorAsync(request, createMetadataJson, bound, ct) is { } createConfigError)
                    return createConfigError;

                // Create new item - ID is auto-generated; ordinal 0 makes AddItemAsync place it last
                var item = new ContentZoneItemDTO
                {
                    ComponentName = request.ComponentName,
                    ComponentPropertiesJson = propertiesJson,
                    MetadataJson = createMetadataJson,
                    IsActive = true
                };
                WidgetConfigurationJson.ApplyRelations(item.Version, configType, relations);
                ZoneRelations.Place(item.Version, zoneNodeId, 0);
                if (await SettingsRefusalAsync(null, null, item, ct) is { } createRefused)
                    return createRefused;

                var createdItem = await _service.AddItemAsync(zoneNodeId, item, ct);

                var routeError = await RegisterOwnerlessWidgetRoutesAsync(
                    item.ComponentName, createdItem.Version.Node!.Id, zoneNodeId, request.ParentPageNodeId, createdItem.IsActive, ct);
                if (routeError != null)
                    return routeError;

                return Ok(new { success = true, itemId = createdItem.Version.Node.Id, zoneId = zoneNodeId });
            }
        }
        catch (InvalidOperationException ex) when (ex.Message == IContentZoneService.OwnerlessZoneMessage)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException) when (refusal.Reason != null)
        {
            return Refused(refusal)!;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to save content zone item.");
            return StatusCode(500, new { error = "Failed to save item." });
        }
    }

    /// <summary>
    /// Delete a content zone item.
    /// </summary>
    [HttpDelete("items/{itemId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteItem(Guid itemId, CancellationToken ct)
    {
        using var refusal = LifecycleRefusalScope.Begin();
        try
        {
            var item = await _service.GetItemByNodeIdAsync(itemId, ct);

            // Remove first, then sweep: a removal that fails (or loses a race) must not leave a live item routeless.
            var deleted = await _service.RemoveItemAsync(itemId, ct);
            if (!deleted)
                return Refused(refusal) ?? ItemNotFound();

            if (item != null)
            {
                var routeError = await RegisterOwnerlessWidgetRoutesAsync(
                    item.ComponentName, item.Version.Node.Id, item.ContentZoneNodeId, null, false, ct);
                if (routeError != null)
                    return routeError;
            }

            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to delete content zone item.");
            return StatusCode(500, new { error = "Failed to delete item." });
        }
    }

    /// <summary>
    /// Moves an item to a 0-based position in a zone: a reorder within its own zone, or a move to
    /// another zone of the same page (a draft until the page is published). Used by the zone editor's
    /// drag-and-drop and keyboard reordering.
    /// </summary>
    [HttpPost("items/{itemId:guid}/move")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MoveItem(Guid itemId, [FromBody] MoveItemRequest request, CancellationToken ct)
    {
        if (request == null)
            return BadRequest(new { error = "Request body is required." });

        if (request.TargetZoneId == Guid.Empty)
            return BadRequest(new { error = "Target zone is required." });

        using var refusal = LifecycleRefusalScope.Begin();
        try
        {
            var (success, errorMessage) = await _service.MoveItemAsync(itemId, request.TargetZoneId, request.Position, ct, request.ExpectedVersionNumber);
            if (!success)
            {
                if (Refused(refusal) is { } refused)
                    return refused;

                if (errorMessage == IContentZoneService.ItemNotFoundMessage)
                    return NotFound(new { error = errorMessage });

                if (errorMessage == ContentStore<ContentZoneItemDTO>.StaleVersionMessage)
                    return StaleItem();

                return BadRequest(new { error = errorMessage ?? "Failed to move item." });
            }

            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to move content zone item.");
            return StatusCode(500, new { error = "Failed to move item." });
        }
    }

    /// <summary>
    /// Get a specific item for editing.
    /// </summary>
    [HttpGet("items/{itemId:guid}")]
    public async Task<IActionResult> GetItem(Guid itemId, CancellationToken ct)
    {
        // An item the user may not view stays unknown.
        if (_items != null && !await _items.AllowsAsync(User, ContentPermissions.View, itemId, ct: ct))
            return ItemNotFound();

        var item = await _service.GetItemByNodeIdAsync(itemId, ct);

        if (item == null)
            return ItemNotFound();

        var settings = WidgetConfigurationJson.HydrateRelations(
            await WidgetConfigurationJson.ResolveConfigurationTypeAsync(_widgetRegistry, item.ComponentName, ct),
            item.ComponentPropertiesJson,
            item.Version.EffectiveRelations());
        // The settings the user may not view are never sent.
        if (_fieldAccess != null && (await _fieldAccess.ForSettingsAsync(ItemType, itemId, item.ComponentName, ct)).Hidden is { Count: > 0 } hidden)
            settings = ComponentSettings.Without(settings, hidden);

        return Ok(new
        {
            id = item.Version.Node.Id,
            zoneId = item.ContentZoneNodeId,
            componentName = item.ComponentName,
            componentPropertiesJson = settings,
            metadataJson = item.MetadataJson,
            ordinal = item.Ordinal,
            isActive = item.IsActive
        });
    }

    /// <summary>Validates extracted config relations as the config type's own declarations.</summary>
    /// <summary>
    /// The payload's <c>[FormProperty]</c> checks (<see cref="WidgetConfigurationJson.ValidateAsync"/>, on the
    /// unstripped JSON) for the display mode the item renders in: a create's chosen metadata, an update's
    /// stored metadata (this endpoint never changes it). Null when the payload is valid.
    /// </summary>
    private async Task<IActionResult?> ConfigurationErrorAsync(
        SaveItemRequest request, string? metadataJson, IReadOnlyCollection<string> inheritBound, CancellationToken ct)
    {
        var errors = await WidgetConfigurationJson.ValidateAsync(_widgetRegistry, request.ComponentName, request.ComponentPropertiesJson,
            WidgetMetadataJson.EffectiveDisplayMode(metadataJson, await _widgetRegistry.GetByNameAsync(request.ComponentName, ct)),
            inheritBound, ct);
        return errors.Count == 0 ? null : BadRequest(new { error = string.Join(" ", errors) });
    }

    private async Task<AdminSaveResult?> ValidateConfigRelationsAsync(
        Type? configType, IReadOnlyList<RelationValue> relations, string componentName,
        IReadOnlyCollection<string> inheritBound, CancellationToken ct)
    {
        if (configType == null)
            return null;

        var config = Activator.CreateInstance(configType)!;
        RelationProperties.Write(config, relations, ContentRelationRegistry.ConfigPrefix);
        var displayName = (await _widgetRegistry.GetByNameAsync(componentName, ct))?.DisplayName ?? componentName;
        return inheritBound.Count == 0
            ? await _relationBinder.ValidateAsync(config, displayName, ct)
            : await _relationBinder.ValidateAsync(config, displayName, inheritBound, ct);
    }

    /// <summary>
    /// Updates the per-item widget metadata (the cog editor's values). Validated as a
    /// <see cref="WidgetMetadata"/> and saved through the zone service, which auto-publishes like
    /// every other item write.
    /// </summary>
    [HttpPut("items/{itemId:guid}/metadata")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateItemMetadata(Guid itemId, [FromBody] UpdateItemMetadataRequest request, CancellationToken ct)
    {
        if (request == null)
            return BadRequest(new { error = "Request body is required." });

        using var refusal = LifecycleRefusalScope.Begin();
        try
        {
            var existing = await _service.GetItemByNodeIdAsync(itemId, ct);
            if (existing == null)
                return ItemNotFound();

            // Reject up front so the client gets the friendly message, not "item not found".
            if (StaleCheck(existing, request.ExpectedVersionNumber) is { } stale)
                return stale;

            // The dialog always saves the whole document, so an empty body clears the metadata. It
            // still goes through Normalize, so clearing keeps a grandfathered List (the dialog of a
            // widget that lost list support hides the field and may serialize nothing at all).
            var source = string.IsNullOrWhiteSpace(request.MetadataJson) ? "{}" : request.MetadataJson;
            var validation = WidgetMetadataJson.Normalize(
                source,
                await _widgetRegistry.GetByNameAsync(existing.ComponentName, ct),
                WidgetMetadataJson.StoresList(existing.MetadataJson),
                out var metadataJson);
            if (validation != null)
                return BadRequest(new { error = validation.ErrorMessage });

            // Only the metadata column changes; everything else is preserved from the existing item.
            var updated = existing with { MetadataJson = metadataJson };
            var ok = await _model.UpdateItemAsync(updated, ct, request.ExpectedVersionNumber);
            if (!ok)
                return Refused(refusal) ?? ItemWriteFailed(request.ExpectedVersionNumber);

            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to update content zone item metadata.");
            return StatusCode(500, new { error = "Failed to update metadata." });
        }
    }

    /// <summary>
    /// The response for an item update the service rejected after the controller's own version
    /// pre-check passed. With an expected version, that is a concurrent write landing between the
    /// pre-check and the save (the store re-checks the version), so it gets the same 409 as the
    /// pre-check rather than a misleading "not found".
    /// </summary>
    private IActionResult ItemWriteFailed(int? expectedVersionNumber)
        => expectedVersionNumber.HasValue ? StaleItem() : ItemNotFound();

    /// <summary>The 403 when the write changes a field or widget setting the user may not edit, else null.</summary>
    private async Task<IActionResult?> SettingsRefusalAsync(Guid? nodeId, ContentZoneItemDTO? before, ContentZoneItemDTO after, CancellationToken ct)
        => _fieldGuard != null && await _fieldGuard.RefusalAsync(ItemType, nodeId, before, after, ct) is { } refusal
            ? StatusCode(StatusCodes.Status403Forbidden, new { error = refusal })
            : null;

    /// <summary>The 403 with the gate's reason when it refused the write, else null.</summary>
    private IActionResult? Refused(LifecycleRefusalScope refusal)
        => refusal.Reason is { } reason ? StatusCode(StatusCodes.Status403Forbidden, new { error = reason }) : null;

    private IActionResult ItemNotFound() => NotFound(new { error = IContentZoneService.ItemNotFoundMessage });

    private IActionResult StaleItem() => Conflict(new { error = ContentStore<ContentZoneItemDTO>.StaleVersionMessage });

    /// <summary>The 409 when <paramref name="item"/> is no longer the version the client rendered, else null.</summary>
    /// <summary>
    /// The stale answer when the item moved past the caller's version. An item shown through its fallback starts the
    /// write variant, so only that variant's own draft counts.
    /// </summary>
    private IActionResult? StaleCheck(ContentZoneItemDTO item, int? expectedVersionNumber)
        => VariantVersionCheck.IsStale(item.Version, expectedVersionNumber, _variantScope.Current) ? StaleItem() : null;

    /// <summary>
    /// Clears the widget routes of an item in an ownerless zone (a global zone of an older release), which
    /// has no page to route under. An item in a page's or page layout's zone is a draft until its root is
    /// published, so its routes are left to the page publish cascade (a layout registers none). Returns the
    /// error response when the route write fails, otherwise null.
    /// </summary>
    private async Task<IActionResult?> RegisterOwnerlessWidgetRoutesAsync(
        string componentName, Guid itemNodeId, Guid zoneNodeId, Guid? parentPageNodeId, bool isActive, CancellationToken ct)
    {
        var pageNodeId = parentPageNodeId ?? await _service.GetParentPageNodeForZoneAsync(zoneNodeId, ct);
        if (pageNodeId.HasValue)
            return null;

        var routeResult = await _routeRegistration.TryRegisterWidgetRoutesAsync(
            componentName, itemNodeId, null, isActive, metadataJson: null, ct);
        return routeResult.Success
            ? null
            : StatusCode(500, new { error = routeResult.ErrorMessage ?? "Failed to register widget route." });
    }
}
