using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Pages;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.WidgetInheritance;
using WebWayCMS.ViewComponents.SlotDiscovery;

namespace WebWayCMS.ViewComponents;

/// <summary>
/// ViewComponent that renders a content zone by slot name.
/// Content zones contain a list of other view components configured in the database.
/// Every zone is resolved through its owner (the zone's Owner relation plus the slot): the page for a page view's
/// zone, the container item for a nested zone, and — for a <c>layout: true</c> zone in an MVC layout file — the page
/// layout that names the executing layout file (<see cref="IPageLayoutResolver.ResolveForFileAsync"/>). A zone with no
/// owner to resolve renders nothing.
/// When an admin user is viewing, an edit mode is displayed allowing inline management.
///
/// Every zone extends the <see cref="WidgetContext"/> its items render under: the outermost zone on a page
/// starts it with a page frame, each zone resolves its items' "inherit from parent" bindings against it and
/// then adds its own zone frame (its items, i.e. each widget's siblings).
/// </summary>
public class ContentZoneViewComponent : ViewComponent
{
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<ContentZoneViewComponent>();

    private readonly IContentZoneReader _model;
    private readonly IWidgetRegistry _registry;

    public ContentZoneViewComponent(IContentZoneReader model, IWidgetRegistry registry)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    /// <summary>
    /// Renders the content zone for the given slot name within the current context.
    /// </summary>
    /// <param name="zoneName">The slot name, e.g. "Main", "Sidebar".</param>
    /// <param name="layout">
    /// True for a layout zone: a zone in an MVC layout file, owned by the page layout that names that file (the page's
    /// page layout, else the site default, else the first one naming the file). Renders nothing with none.
    /// </param>
    /// <param name="editMode">When true, renders the edit UI regardless of the current user's role.</param>
    /// <param name="zoneId">When provided, skips name/page resolution and fetches the zone directly by node id.</param>
    public async Task<IViewComponentResult> InvokeAsync(
        string? zoneName = null,
        bool layout = false,
        bool editMode = false,
        Guid? zoneId = null)
    {
        var ct = HttpContext.RequestAborted;

        // A slot-discovery render (IWidgetSlotDiscovery) only notes which of the container's zones its view
        // shows: nothing is loaded or created, and nothing nested renders.
        if (ViewData[SlotDiscoveryRecorder.ViewDataKey] is SlotDiscoveryRecorder recorder)
        {
            if (!layout && !zoneId.HasValue && !string.IsNullOrWhiteSpace(zoneName)
                && ViewData["ContentZone:ParentItemId"] as Guid? == recorder.ItemNodeId)
                recorder.Record(zoneName);
            return Content(string.Empty);
        }

        // A nested zone inside a zone being edited is edited too. Inheritance only ever turns edit
        // mode on: an ancestor rendering in View mode must not override an explicit editMode:true
        // (e.g. a view rendered inside a public zone that embeds an inline editor).
        if (ViewData["ContentZone:RenderMode"] is WidgetRenderMode.Edit)
            editMode = true;

        ContentZoneViewModel? vm;

        Guid? pageNodeIdForVm = null;

        // The page whose zone tree this zone belongs to (edit mode only): lets the zone editor tell
        // which zones a widget may be dragged between. Unknown until resolved below.
        Guid? ownerPageNodeId = null;
        var ownerResolved = false;

        if (zoneId.HasValue)
        {
            // Direct lookup by zone node id - bypasses name/page resolution
            vm = await _model.GetViewModelByIdAsync(zoneId.Value, ct);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(zoneName))
                return Content(string.Empty);

            // Set for each rendered item by WidgetViewComponent (from the item's configuration) and by
            // the shipped zone views.
            var parentItemNodeId = ViewData["ContentZone:ParentItemId"] as Guid?;

            // Rendered inside a zone (the enclosing zone set the render mode) but with no owning item:
            // falling back to the page slot or zone name could resolve the enclosing zone itself and
            // recurse forever, so render nothing.
            if (!layout && !parentItemNodeId.HasValue && ViewData.ContainsKey("ContentZone:RenderMode"))
            {
                _logger.Warning(
                    "Nested content zone '{ZoneName}' has no owning zone item; it is not rendered. A widget that renders nested zones must derive from WidgetViewComponent, or its zone view must set ViewData[\"ContentZone:ParentItemId\"].",
                    zoneName);
                return Content(string.Empty);
            }

            if (!layout && parentItemNodeId.HasValue)
            {
                // Nested zone owned by the zone item (e.g. a Layout widget) rendering it, so the
                // nested content moves with the item.
                vm = await _model.GetOrCreateViewModelByItemSlotAsync(parentItemNodeId.Value, zoneName, ct);

                // An enclosing edit-mode zone already resolved the owning root (page or page layout); null (an
                // ownerless zone) is a resolved answer too, so it is inherited rather than looked up again.
                if (ViewData.ContainsKey("ContentZone:OwnerPageId"))
                {
                    ownerPageNodeId = ViewData["ContentZone:OwnerPageId"] as Guid?;
                    ownerResolved = true;
                }
            }
            else if (layout)
            {
                // Layout zone: owned by the page layout naming the layout file this zone is in.
                var pageLayout = await ResolvePageLayoutAsync(ct);
                if (pageLayout == null)
                    return Content(string.Empty);

                pageNodeIdForVm = pageLayout.NodeId;
                ownerPageNodeId = pageLayout.NodeId;
                ownerResolved = true;
                vm = await _model.GetOrCreateViewModelByPageSlotAsync(pageLayout.NodeId, zoneName, ct);
            }
            else if (HttpContext.Items["CMS:PageData"] is PageDTO pageData)
            {
                // Top-level page zone: owned by the page.
                pageNodeIdForVm = pageData.Version.Node.Id;
                ownerPageNodeId = pageNodeIdForVm;
                ownerResolved = true;
                vm = await _model.GetOrCreateViewModelByPageSlotAsync(pageData.Version.Node.Id, zoneName, ct);
            }
            else
            {
                // Not a page view, a layout zone or a nested zone: nothing owns it.
                return Content(string.Empty);
            }
        }

        if (vm == null)
        {
            vm = new ContentZoneViewModel
            {
                Id = Guid.Empty,
                Name = zoneName ?? string.Empty,
                RawZoneName = zoneName ?? string.Empty,
                ZoneObjects = new List<ContentZoneObject>(),
                CanEdit = editMode,
                ParentPageNodeId = pageNodeIdForVm
            };
        }
        else
        {
            vm.CanEdit = editMode;
            vm.RawZoneName = zoneName ?? vm.Name;
            vm.ParentPageNodeId = pageNodeIdForVm;
        }

        MarkUninstalledItems(vm);
        if (!editMode)
            vm.ZoneObjects = vm.ZoneObjects.Where(o => o.IsInstalled).ToList();

        await ExtendWidgetContextAsync(vm, zoneName, ct);

        // Thread the render mode down so widgets and nested zones (e.g. inside a Layout widget)
        // resolve the correct view mode. Edit in the zone editor, View everywhere else.
        ViewData["ContentZone:RenderMode"] = editMode ? WidgetRenderMode.Edit : WidgetRenderMode.View;

        if (editMode)
        {
            if (!ownerResolved && vm.Id != Guid.Empty)
                ownerPageNodeId = await _model.GetParentPageNodeForZoneAsync(vm.Id, ct);
            vm.OwnerPageNodeId = ownerPageNodeId;
            ViewData["ContentZone:OwnerPageId"] = ownerPageNodeId;

            // The page zone editor lists the zones its widgets own that nothing rendered (ZoneEditRenderLog).
            // A fallback VM for an unresolvable zone has no node id and must not pollute the log's zone set.
            var renderLog = ZoneEditRenderLog.For(HttpContext);
            if (vm.Id != Guid.Empty)
            {
                renderLog.ZoneRendered(vm.Id);
                foreach (var item in vm.ZoneObjects)
                    renderLog.ItemRendered(item.Id);
            }

            ViewData["ComponentsByCategory"] = await UsableComponentsAsync(vm.Id, ct);
            return View("Edit", vm);
        }

        if (vm.ZoneObjects?.Any() != true)
            return Content(string.Empty);

        return View(vm);
    }

    /// <summary>
    /// The widgets the editor offers for the zone: those the user may add to it (a create of the widget,
    /// <see cref="IContentFieldAccess.UsableComponentsAsync"/>); every widget without the permission services.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, IReadOnlyList<WidgetRegistrationInfo>>> UsableComponentsAsync(Guid zoneNodeId, CancellationToken ct)
    {
        var byCategory = await _registry.GetComponentsByCategoryAsync(ct);
        if (HttpContext.RequestServices?.GetService<IContentFieldAccess>() is not { } access)
            return byCategory;
        var usable = await access.UsableComponentsAsync(
            ZoneItemComponentDescriber.ItemContentType, zoneNodeId == Guid.Empty ? null : zoneNodeId,
            byCategory.Values.SelectMany(c => c).Select(w => w.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), ct);
        return byCategory
            .Select(c => (c.Key, Widgets: (IReadOnlyList<WidgetRegistrationInfo>)c.Value.Where(w => usable.Contains(w.Name)).ToList()))
            .Where(c => c.Widgets.Count > 0)
            .ToDictionary(c => c.Key, c => c.Widgets);
    }

    /// <summary>Marks the items whose widget this host does not have: invoking an unknown view component throws.</summary>
    private void MarkUninstalledItems(ContentZoneViewModel vm)
    {
        if (HttpContext.RequestServices?.GetService<IViewComponentSelector>() is not { } components)
            return;

        foreach (var item in vm.ZoneObjects)
        {
            item.IsInstalled = components.SelectComponent(item.ComponentName) != null;
            if (!item.IsInstalled)
                _logger.Debug("Zone item {ItemId} uses the widget {ComponentName}, which is not installed.", item.Id, item.ComponentName);
        }
    }

    /// <summary>
    /// The page layout owning a layout zone: the one naming the layout file being rendered (the executing file, a
    /// <c>/Views/Shared/_Layout*.cshtml</c>), or null.
    /// </summary>
    private async Task<ResolvedPageLayout?> ResolvePageLayoutAsync(CancellationToken ct)
    {
        var resolver = HttpContext.RequestServices?.GetService<IPageLayoutResolver>();
        var file = ResolvedPageLayout.NameOf(ViewContext?.ExecutingFilePath);
        if (resolver == null || file == null)
            return null;

        return await resolver.ResolveForFileAsync(HttpContext, file, ct);
    }

    /// <summary>
    /// Resolves each item's inherit bindings against the context this zone renders in (started with a page
    /// frame when this is the page's outermost zone), then adds this zone's frame for its items to inherit.
    /// </summary>
    private async Task ExtendWidgetContextAsync(ContentZoneViewModel vm, string? zoneName, CancellationToken ct)
    {
        var context = ViewData[WidgetContext.ViewDataKey] as WidgetContext ?? WidgetContext.Empty;
        if (context.Frames.Count == 0 && HttpContext.Items["CMS:PageData"] is PageDTO page)
            context = context.Push(await PageFrameAsync(page, ct));

        var resolver = HttpContext.RequestServices?.GetService<IWidgetInheritanceResolver>();
        var items = vm.ZoneObjects ?? [];
        if (resolver != null)
        {
            foreach (var item in items)
            {
                if (item.ComponentProperties is WidgetConfiguration { InheritBindings.Count: > 0 } config)
                    await resolver.ResolveAsync(context, config, ct);
            }
        }

        ViewData[WidgetContext.ViewDataKey] = context.Push(new WidgetContextFrame
        {
            Kind = WidgetContextFrameKind.Zone,
            NodeId = vm.Id,
            Slot = zoneName ?? vm.Name,
            ZoneItems = items
                .OrderBy(i => i.Ordinal)
                .Select(i => new WidgetContextZoneItem(i.Id, i.ComponentName, i.Ordinal, i.ComponentProperties))
                .ToList()
        });
    }

    /// <summary>
    /// The root frame: the page itself (type <c>pages</c>) and the targets of its configuration's relations
    /// (<c>config.*</c> rows on the page's version, typed by the page controller's configuration type).
    /// </summary>
    private async Task<WidgetContextFrame> PageFrameAsync(PageDTO page, CancellationToken ct)
    {
        var subjects = new List<WidgetContextSubject> { new(page.Version.Node.Id, WidgetInheritOptionsProvider.PageContentType, null) };

        var pageControllers = HttpContext.RequestServices?.GetService<IPageControllerRegistry>();
        var configType = pageControllers == null
            ? null
            : (await pageControllers.GetByNameAsync(page.ControllerName, ct))?.ConfigurationType;
        if (configType != null)
        {
            var relations = page.Version.EffectiveRelations().ToList();
            foreach (var declared in RelationProperties.Describe(configType))
            {
                subjects.AddRange(relations
                    .Where(r => r.Name == RelationProperties.ConfigPrefix + declared.Name)
                    .OrderBy(r => r.Ordinal)
                    .Select(r => new WidgetContextSubject(r.TargetNodeId, declared.Attribute.TargetContentType, declared.Name)));
            }
        }

        return new WidgetContextFrame
        {
            Kind = WidgetContextFrameKind.Page,
            NodeId = page.Version.Node.Id,
            ComponentName = page.ControllerName,
            Subjects = subjects
        };
    }
}
