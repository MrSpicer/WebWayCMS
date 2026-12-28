using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

using WebWayCMS.ContentDelivery.Models;
using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;
using WebWayCMS.Routing;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.ContentDelivery;

/// <inheritdoc cref="IPageDeliveryReader"/>
internal sealed class PageDeliveryReader : IPageDeliveryReader
{
    private const string DefaultView = "default";

    private readonly ICmsUrlMatcher _urls;
    private readonly PageDeliveryRules _rules;
    private readonly AdminPathOptions _adminPaths;
    private readonly IContentTypeRegistry _types;
    private readonly DeliveredFieldReader _fields;
    private readonly AnonymousFieldAccess _access;
    private readonly IContentZoneReader _zones;
    private readonly IWidgetRegistry _widgets;
    private readonly IWidgetInheritanceResolver _inheritance;
    private readonly IPageLayoutResolver _layouts;
    private readonly IPageHeadBuilder _head;
    private readonly ISiteContext _site;

    public PageDeliveryReader(
        ICmsUrlMatcher urls, PageDeliveryRules rules, IOptions<AdminPathOptions> adminPaths, IContentTypeRegistry types,
        DeliveredFieldReader fields, AnonymousFieldAccess access, IContentZoneReader zones, IWidgetRegistry widgets,
        IWidgetInheritanceResolver inheritance, IPageLayoutResolver layouts, IPageHeadBuilder head, ISiteContext site)
    {
        _urls = urls ?? throw new ArgumentNullException(nameof(urls));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _adminPaths = (adminPaths ?? throw new ArgumentNullException(nameof(adminPaths))).Value;
        _types = types ?? throw new ArgumentNullException(nameof(types));
        _fields = fields ?? throw new ArgumentNullException(nameof(fields));
        _access = access ?? throw new ArgumentNullException(nameof(access));
        _zones = zones ?? throw new ArgumentNullException(nameof(zones));
        _widgets = widgets ?? throw new ArgumentNullException(nameof(widgets));
        _inheritance = inheritance ?? throw new ArgumentNullException(nameof(inheritance));
        _layouts = layouts ?? throw new ArgumentNullException(nameof(layouts));
        _head = head ?? throw new ArgumentNullException(nameof(head));
        _site = site ?? throw new ArgumentNullException(nameof(site));
    }

    public async Task<DeliveredPage?> GetByUrlAsync(HttpContext httpContext, string path, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var url = _urls.Read(path);
        if (url.IsUnreachable || _adminPaths.Covers(url.Path) || _types.Get(PageComponentDescriber.PageContentType) is not { IsDelivered: true } type)
            return null;
        if (url.Culture.Length > 0)
            httpContext.Items[CmsRequestCulture.ItemKey] = url.Culture;

        if (await _urls.MatchAsync(url.Path, ct) is not { MissingPageNodeId: null, Page: { } page, PageType: { } pageType } match
            || (await _rules.DeliveredAsync([page], ct)).Count == 0)
            return null;

        var item = (await _fields.ReadAsync(type, [page], _site.DefaultCulture(), ct))[0];
        var allows = await _access.ForAsync(type.Key, [item.Id], ct);
        var subject = PublishedSubject.Of(page) with { ComponentKind = PermissionTargetKind.PageType, ComponentKey = pageType.Name };
        var context = WidgetContext.Empty.Push(WidgetContextFrames.OfPage(page, pageType.ConfigurationType));
        var layout = await _layouts.ResolveForPageAsync(page, match.Configuration, ct);
        return new DeliveredPage(
            item.Id, item.Type, item.Title, item.Slug, item.Culture, item.PublishedUtc, item.Fields,
            pageType.Name,
            DeliveredFieldReader.Settings(pageType.Name, match.Configuration, setting => allows(subject, setting)),
            match.RouteValues,
            await HeadAsync(
                httpContext, path,
                item.Title == null ? page with { Version = page.Version with { Title = string.Empty } } : page,
                Viewable(pageType.Name, match.Configuration, setting => allows(subject, setting)),
                match, ct),
            layout == null
                ? null
                : new DeliveredLayout(
                    layout.NodeId, layout.ViewName, await ZonesAsync(await _zones.GetPageZoneSlotsAsync(layout.NodeId, ct), context, ct)),
            await ZonesAsync(await _zones.GetPageZoneSlotsAsync(item.Id, ct), context, ct));
    }

    /// <summary>The head of the page's own request: the builder reads the matched page and the URL from it.</summary>
    /// <param name="page">The page, and <paramref name="configuration"/> its settings, without what a visitor may not view.</param>
    private Task<PageHead> HeadAsync(
        HttpContext httpContext, string path, PageDTO page, object? configuration, CmsUrlMatch match, CancellationToken ct)
    {
        var request = new DefaultHttpContext { RequestServices = httpContext.RequestServices };
        request.Request.Path = "/" + path.TrimStart('/');
        request.Request.RouteValues = new RouteValueDictionary(match.RouteValues);
        request.Items[CMSRouteTransformer.PageDataItemKey] = page;
        request.Items[CMSRouteTransformer.PageConfigItemKey] = configuration;
        request.Items[CMSRouteTransformer.RouteDataItemKey] = match.Route;
        return _head.BuildAsync(request, null, ct);
    }

    /// <summary>
    /// <paramref name="settings"/>, or a copy in which each one <paramref name="allows"/> refuses has its default. The settings that are
    /// never delivered count too: the head holds the page's CSS and extra tags.
    /// </summary>
    private static object? Viewable(string pageType, object? settings, Func<string, bool> allows)
    {
        if (settings == null)
            return null;
        var type = settings.GetType();
        var denied = ComponentSettings.Of(pageType, type).Where(s => !allows(s.Field)).Select(s => s.Property).ToList();
        return denied.Count == 0
            ? settings
            : DynamicConfigurationForm.Materialize(type, ComponentSettings.Without(JsonSerializer.Serialize(settings, type), denied));
    }

    /// <summary>
    /// The zones in <paramref name="slots"/> and what they hold, each widget's inherited settings read from
    /// <paramref name="context"/>. A zone or widget a visitor may not view is left out, as is a widget this host does not have.
    /// </summary>
    private async Task<IReadOnlyList<DeliveredZone>> ZonesAsync(IEnumerable<PageZoneSlot> slots, WidgetContext context, CancellationToken ct)
    {
        var zones = new List<DeliveredZone>();
        foreach (var slot in slots)
        {
            if (await _zones.GetViewModelByIdAsync(slot.ZoneNodeId, ct) is not { } zone)
                continue;

            var installed = new List<ContentZoneObject>();
            foreach (var item in zone.ZoneObjects)
            {
                if (context.IsAncestorItem(item.Id) || await _widgets.GetByNameAsync(item.ComponentName, ct) == null)
                    continue;
                if (item.ComponentProperties is WidgetConfiguration { InheritBindings.Count: > 0 } bound)
                    await _inheritance.ResolveAsync(context, bound, ct);
                installed.Add(item);
            }
            zone.ZoneObjects = installed;
            zones.Add(new DeliveredZone(
                slot.SlotName, await WidgetsAsync(installed, context.Push(WidgetContextFrames.OfZone(zone, slot.SlotName)), ct)));
        }
        return zones;
    }

    private async Task<IReadOnlyList<DeliveredWidget>> WidgetsAsync(
        IReadOnlyList<ContentZoneObject> items, WidgetContext context, CancellationToken ct)
    {
        var ids = items.Select(i => i.Id).ToList();
        var allows = await _access.ForAsync(ZoneItemComponentDescriber.ItemContentType, ids, ct);
        var nested = await _zones.GetItemZoneSlotsAsync(ids, ct);
        var widgets = new List<DeliveredWidget>();
        foreach (var item in items)
        {
            var subject = new PublishedSubject(item.Id, item.Culture, item.Segment, PermissionTargetKind.Widget, item.ComponentName);
            var configuration = item.ComponentProperties as WidgetConfiguration;
            var isList = item.Metadata.DisplayMode == WidgetDisplayMode.List;
            var view = isList ? configuration?.ListViewName : configuration?.ViewName;
            var inside = configuration == null
                ? context
                : context.Push(WidgetContextFrames.OfItem(item.Id, item.ComponentName, configuration));
            widgets.Add(new DeliveredWidget(
                item.Id,
                item.ComponentName,
                string.IsNullOrWhiteSpace(view) ? DefaultView : view,
                isList ? "list" : "single",
                DeliveredFieldReader.Settings(item.ComponentName, item.ComponentProperties, setting => allows(subject, setting)),
                nested.TryGetValue(item.Id, out var slots) ? await ZonesAsync(slots, inside, ct) : []));
        }
        return widgets;
    }
}
