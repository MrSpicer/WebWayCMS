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
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentZone;

/// <summary>The zone item admin screens: every item with its zone, owner and publish state. Writes go through <see cref="ContentZoneItemModel"/>.</summary>
public sealed class ContentZoneItemAdminHandler : AdminCrudModel<ContentZoneItemDTO>
{
    private readonly ContentZoneModel _zones;

    public ContentZoneItemAdminHandler(
        ContentZoneItemModel writes, IContentStore<ContentZoneItemDTO> store, ContentZoneModel zones, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
        _zones = zones ?? throw new ArgumentNullException(nameof(zones));
    }

    public override string[]? WriteRoles => null;

    public override string IndexViewPath => "~/Views/AdminContentZone/ContentZoneItems.cshtml";

    public override string UpsertViewPath => "~/Views/AdminContentZone/ContentZoneItemUpsert.cshtml";

    /// <summary>The first page of every zone item (<see cref="GetIndexViewModelAsync(IQueryCollection, CancellationToken)"/>).</summary>
    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(QueryCollection.Empty, ct);

    /// <summary>
    /// One page of the zone items' current drafts (removed ones included, so they can be edited or restored), with
    /// their zone, slot, owner and publish state: every item newest first, or only the named zone's by position when
    /// the query names an existing one. Within the page, rows are grouped by owner, slot and position.
    /// </summary>
    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var key = query.Keys.FirstOrDefault(k => string.Equals(k, ContentZoneItemModel.ZoneQueryKey, StringComparison.OrdinalIgnoreCase));
        var zone = key != null && Guid.TryParse(query[key].FirstOrDefault(), out var zoneNodeId)
            ? await _zones.GetByIdAsync(zoneNodeId, ct)
            : null;

        var (skip, take) = ListPaging.FromQuery(query);
        var page = zone != null
            ? await _zones.GetCurrentDraftItemsInZonePageAsync(zone.Version.Node.Id, skip, take, ct)
            : await _zones.GetCurrentDraftItemsPageAsync(skip, take, ct);
        var items = page.Items;
        var zones = zone != null
            ? new Dictionary<Guid, ContentZoneDTO> { [zone.Version.Node.Id] = zone }
            : (await _zones.GetZonesAsync(items.Select(i => i.ContentZoneNodeId).Distinct().ToList(), ct)).ToDictionary(z => z.Version.Node.Id);
        var owners = await _zones.GetZoneOwnerSummariesAsync(items.Select(i => i.ContentZoneNodeId).Distinct().ToList(), ct);
        var published = await _zones.GetPublishedItemNodeIdsAsync(ct);
        // By content, as the Pages list: a draft left equal to what is live (a discard, a revert) is not pending.
        var pending = await _zones.GetItemsWithUnpublishedChangesAsync(items.Select(i => i.Version.Node.Id).ToList(), ct);

        // A container owner is labelled like any item: from the list when it is in it, else loaded.
        var labels = items.ToDictionary(i => i.Version.Node.Id, ContentZoneModel.ItemLabel);
        foreach (var ownerId in owners.Values
                     .Where(o => o.OwnerContentTypeKey == ZoneRelations.ItemContentType && !labels.ContainsKey(o.OwnerNodeId))
                     .Select(o => o.OwnerNodeId)
                     .Distinct()
                     .ToList())
        {
            var owner = await _zones.GetItemByNodeIdAsync(ownerId, ct);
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

    public override Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default)
        => Task.FromResult(Enumerable.Empty<object>());

    public override Task<ContentPage<object>> GetApiListPageAsync(int skip, int take, CancellationToken ct = default)
        => Task.FromResult(ContentPage<object>.From([], skip, take));
}
