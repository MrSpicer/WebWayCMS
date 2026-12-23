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
using WebWayCMS.Services.Themes;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.ContentZone;

/// <summary>The content zone admin screens. Writes go through <see cref="ContentZoneModel"/>.</summary>
public sealed class ContentZoneAdminHandler : AdminCrudModel<ContentZoneDTO>
{
    private readonly IContentZoneService _service;
    private readonly ICMSRouteService _routeService;
    private readonly ContentZoneRegistryHandler _registryHandler;

    public ContentZoneAdminHandler(
        ContentZoneModel writes,
        IContentStore<ContentZoneDTO> store,
        IContentZoneService service,
        IWidgetRegistry registry,
        IViewDiscoveryService viewDiscoveryService,
        ICMSRouteService routeService,
        IContentVariantScope? variantScope = null,
        IThemeViewDiscovery? themeViews = null)
        : base(writes, store, variantScope)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _routeService = routeService ?? throw new ArgumentNullException(nameof(routeService));
        _registryHandler = new ContentZoneRegistryHandler(
            registry ?? throw new ArgumentNullException(nameof(registry)),
            viewDiscoveryService ?? throw new ArgumentNullException(nameof(viewDiscoveryService)),
            themeViews);
    }

    public override bool IsCultureNeutral => true;

    public override string IndexViewPath => "~/Views/AdminContentZone/ContentZones.cshtml";

    public override string UpsertViewPath => "~/Views/AdminContentZone/ContentZoneUpsert.cshtml";

    public override IAdminRegistryHandler? RegistryHandler => _registryHandler;

    // IAdminCrudHandler members

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(QueryCollection.Empty, ct);

    /// <summary>
    /// One page of the zones: a page's (<c>?pageId=</c>) or a parent zone's (<c>?zoneId=</c>) zones, else every zone,
    /// newest first.
    /// </summary>
    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        ContentPage<ContentZoneDTO> page;
        Guid? filterPageId = null;
        string? filterPageRoute = null;
        Guid? filterParentZoneId = null;
        string? filterParentZoneName = null;

        if (Guid.TryParse(query["pageId"], out var pageId))
        {
            filterPageId = pageId;
            page = ContentPage<ContentZoneDTO>.From(await _service.GetAllByPageAsync(pageId, ct), skip, take);
            var routes = await _routeService.GetByOwningContentAsync(pageId, ct);
            // The zones list shows the page's default-culture URL, never a translation's.
            filterPageRoute = (routes.FirstOrDefault(r => r.Culture.Length == 0) ?? routes.FirstOrDefault())?.Pattern;
        }
        else if (Guid.TryParse(query["zoneId"], out var zoneId))
        {
            filterParentZoneId = zoneId;
            page = ContentPage<ContentZoneDTO>.From(await _service.GetAllByParentZoneAsync(zoneId, ct), skip, take);
            var parentZone = await _service.GetZoneByNodeAsync(zoneId, ct);
            filterParentZoneName = parentZone?.Name ?? parentZone?.Version.Title;
        }
        else
        {
            page = await Store.GetCurrentDraftsPageAsync(skip, take, ct);
        }

        var zones = page.Items.ToList();
        var zoneNodeIds = zones.Select(z => z.Version.Node.Id).ToList();
        var zoneIdsWithChildren = await _service.GetZoneNodeIdsWithChildrenAsync(zoneNodeIds, ct);
        var assignmentCounts = await _service.GetAssignmentCountsByNodeIdAsync(zoneNodeIds, ct);

        return new ContentZoneIndexViewModel
        {
            Zones = zones,
            Paging = ListPaging.Of(page),
            FilterPageId = filterPageId,
            FilterPageRoute = filterPageRoute,
            FilterParentZoneId = filterParentZoneId,
            FilterParentZoneName = filterParentZoneName,
            ZoneIdsWithChildren = zoneIdsWithChildren,
            AssignmentCountsByNodeId = assignmentCounts
        };
    }

    protected override string PickerTitle(ContentZoneDTO item)
        => !string.IsNullOrEmpty(item.Version.Title) ? item.Version.Title : item.Name;
}
