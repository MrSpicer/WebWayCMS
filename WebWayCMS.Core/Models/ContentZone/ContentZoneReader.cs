using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentZone;

/// <inheritdoc cref="IContentZoneReader"/>
public sealed class ContentZoneReader : IContentZoneReader
{
    private readonly IContentZoneService _service;
    private readonly IWidgetRegistry _registry;
    private readonly ZoneItemPropertiesBuilder _properties;

    public ContentZoneReader(IContentZoneService service, IWidgetRegistry registry)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _properties = new ZoneItemPropertiesBuilder(registry);
    }

    // IContentZoneModel members

    public async Task<ContentZoneViewModel> GetOrCreateViewModelByPageSlotAsync(Guid pageNodeId, string slotName, CancellationToken ct = default)
    {
        var (zone, _) = await _service.GetOrCreateByPageSlotAsync(pageNodeId, slotName, ct);
        return await MapToViewModelAsync(zone, ct);
    }

    public async Task<ContentZoneViewModel?> GetViewModelByPageSlotAsync(Guid pageNodeId, string slotName, CancellationToken ct = default)
    {
        var owned = await _service.GetByPageSlotAsync(pageNodeId, slotName, ct);
        if (owned == null)
            return null;

        var zone = await _service.GetZoneByNodeAsync(owned.ZoneNodeId, ct);
        return zone == null ? null : await MapToViewModelAsync(zone, ct);
    }

    public async Task<ContentZoneViewModel> GetOrCreateViewModelByItemSlotAsync(Guid parentItemNodeId, string slotName, CancellationToken ct = default)
    {
        var (zone, _) = await _service.GetOrCreateByItemSlotAsync(parentItemNodeId, slotName, ct);
        return await MapToViewModelAsync(zone, ct);
    }

    public async Task<ContentZoneViewModel?> GetViewModelByItemSlotAsync(Guid parentItemNodeId, string slotName, CancellationToken ct = default)
    {
        var owned = await _service.GetByItemSlotAsync(parentItemNodeId, slotName, ct);
        if (owned == null)
            return null;

        var zone = await _service.GetZoneByNodeAsync(owned.ZoneNodeId, ct);
        return zone == null ? null : await MapToViewModelAsync(zone, ct);
    }

    public async Task<ContentZoneViewModel?> GetViewModelByIdAsync(Guid nodeId, CancellationToken ct = default)
    {
        var zone = await _service.GetZoneByNodeAsync(nodeId, ct);
        return zone == null ? null : await MapToViewModelAsync(zone, ct);
    }

    public async Task<IReadOnlyList<PageZoneSlot>> GetPageZoneSlotsAsync(Guid pageNodeId, CancellationToken ct = default)
    {
        var owned = await _service.GetOwnedZonesForPageAsync(pageNodeId, ct);
        return owned
            .OrderBy(a => a.SlotName, StringComparer.OrdinalIgnoreCase)
            .Select(a => new PageZoneSlot(a.SlotName, a.ZoneNodeId))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<PageZoneSlot>>> GetItemZoneSlotsAsync(
        IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default)
        => (await _service.GetOwnedZonesForItemsAsync(itemNodeIds, ct))
            .GroupBy(a => a.ParentItemNodeId.GetValueOrDefault())
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<PageZoneSlot>)g
                    .OrderBy(a => a.SlotName, StringComparer.OrdinalIgnoreCase)
                    .Select(a => new PageZoneSlot(a.SlotName, a.ZoneNodeId))
                    .ToList());

    public Task<Guid?> GetParentPageNodeForZoneAsync(Guid zoneNodeId, CancellationToken ct = default)
        => _service.GetParentPageNodeForZoneAsync(zoneNodeId, ct);

    public async Task<Guid?> GetParentPageNodeForItemAsync(Guid itemNodeId, CancellationToken ct = default)
        => await _service.GetItemByNodeIdAsync(itemNodeId, ct) is { } item
            ? await _service.GetParentPageNodeForZoneAsync(item.ContentZoneNodeId, ct)
            : null;

    public async Task<IReadOnlyList<UnplacedZoneCandidate>> GetUnplacedCandidatesAsync(Guid pageNodeId, CancellationToken ct = default)
    {
        var zones = await _service.GetItemOwnedZonesForPageAsync(pageNodeId, ct);
        return zones
            .Select(z => new UnplacedZoneCandidate(z.ZoneNodeId, z.Owner.Version.Node.Id, $"{ContentZoneModel.ItemLabel(z.Owner)} › {z.SlotName}"))
            .ToList();
    }

    private async Task<ContentZoneViewModel> MapToViewModelAsync(ContentZoneDTO zone, CancellationToken ct)
    {
        var vm = new ContentZoneViewModel
        {
            Id = zone.Version.Node.Id,
            Name = zone.Name,
            ZoneObjects = new List<ContentZoneObject>()
        };

        if (zone.Version.Node.Id == Guid.Empty)
            return vm;

        var items = await _service.GetItemsAsync(zone.Version.Node.Id, ct);
        var objects = new List<ContentZoneObject>(items.Count);
        foreach (var i in items)
        {
            var widget = await _registry.GetByNameAsync(i.ComponentName, ct);
            var properties = await _properties.BuildComponentPropertiesAsync(i, widget, ct);
            objects.Add(new ContentZoneObject
            {
                Id = i.Version.Node.Id,
                Ordinal = i.Ordinal,
                ZoneId = i.ContentZoneNodeId,
                VersionNumber = i.Version.VersionNumber,
                Culture = i.Version.Culture,
                Segment = i.Version.Segment,
                ComponentName = i.ComponentName,
                ComponentProperties = properties,
                Metadata = properties is WidgetConfiguration config ? config.Metadata! : ZoneItemPropertiesBuilder.EffectiveMetadata(i, widget)
            });
        }
        vm.ZoneObjects = objects;
        return vm;
    }
}
