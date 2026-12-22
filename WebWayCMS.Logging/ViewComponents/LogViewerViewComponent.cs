using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Interfaces;
using WebWayCMS.Logging;
using WebWayCMS.ViewComponents;
using WebWayCMS.Widgets.Configuration;
using WebWayCMS.Widgets.Models;

namespace WebWayCMS.Widgets.ViewComponents;

/// <summary>
/// List-capable, routable, read-only log viewer (Admin only), reading through <see cref="ILogEntryStore"/> (so it
/// does not care where logs are kept or which logging framework wrote them):
///
/// <list type="bullet">
/// <item><b>List</b> renders the log table (<c>?level=</c> / <c>?from=</c> / <c>?to=</c> / <c>?q=</c> filters,
/// <c>?skip=</c> paging) with the <c>adminlist.*</c> views. It owns the <c>entry/{logId:long}</c> route, where it
/// renders that entry with the <c>admin.*</c> views. It yields on another item's widget route.</item>
/// <item><b>Single</b> renders only the entry named by its own route.</item>
/// </list>
///
/// A system Admin sees every entry; any other Admin sees the entries of the current site.
///
/// Only the admin and zone-editor views ship: on a public page (or for a visitor who is not an Admin) the widget
/// renders nothing.
/// </summary>
[ContentZoneComponent(
    DisplayName = "Log Viewer",
    Description = "Lists the application's database log entries (level, time and text filters, paging) and shows one on its own entry/{logId} route.",
    Category = "System",
    ConfigurationType = typeof(LogViewerWidgetConfiguration),
    IconClass = "fa-list-alt",
    Order = 1,
    SupportsList = true
)]
public class LogViewerViewComponent : WidgetViewComponent, IRoutableViewComponent
{
    internal const string RouteDataItemKey = "CMS:RouteData";

    private readonly ILogEntryStore _logs;
    private readonly ISiteContext? _siteContext;

    public LogViewerViewComponent(ILogEntryStore logs, ISiteContext? siteContext = null)
    {
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _siteContext = siteContext;
    }

    /// <summary>The site the visitor's entries are limited to (one that matches nothing without a site), or null for all.</summary>
    private Guid? VisibleSiteId
        => _siteContext == null || HttpContext.User.HasClaim("wwc:system_admin", "true") ? null : _siteContext.SiteId ?? Guid.Empty;

    public async Task<IViewComponentResult> InvokeAsync(LogViewerWidgetConfiguration config)
    {
        config ??= new LogViewerWidgetConfiguration();
        var mode = RenderModeFor(config);

        // The zone editor shows a configuration card; it never lists real log entries.
        if (mode == WidgetRenderMode.Edit)
            return ModeView(config, config);

        // Admin pages only, and only for who may view logs: nothing renders on a public page or for anyone else.
        if (mode is WidgetRenderMode.View or WidgetRenderMode.List || !await IsAllowedAsync(LoggingPermissions.View))
            return Content(string.Empty);

        var ct = HttpContext.RequestAborted;
        if (IsOwnWidgetRoute(config) && RouteLogId() is { } routeLogId)
            return await DetailAsync(config, routeLogId, ct);

        // Another item's widget route: that widget takes the page over.
        if (IsWidgetRouteRequest())
            return Content(string.Empty);

        return DisplayModeFor(config) == WidgetDisplayMode.List
            ? await ListAsync(config, ct)
            : Content(string.Empty);
    }

    private async Task<IViewComponentResult> ListAsync(LogViewerWidgetConfiguration config, CancellationToken ct)
    {
        var query = HttpContext.Request.Query;
        var filter = LogViewerRoutes.ParseFilter(query["level"], query["from"], query["to"], query["q"]);
        var skip = int.TryParse(query["skip"], out var parsedSkip) ? Math.Max(0, parsedSkip) : 0;
        var take = config.EffectivePageSize;

        var page = await _logs.ListAsync(new LogEntryQuery
        {
            MinimumLevel = filter.Level,
            From = filter.From,
            To = filter.To,
            Text = filter.Text,
            SiteId = VisibleSiteId,
            Skip = skip,
            Take = take,
        }, ct);

        return ModeView(config, new LogListViewModel
        {
            Page = page,
            Filter = filter,
            Skip = skip,
            Take = take,
            ListUrl = ListUrl(config),
        });
    }

    /// <summary>
    /// One entry's screen, rendered through a Single-mode copy of the configuration so a List item on its own
    /// route still derives the <c>admin.*</c> views.
    /// </summary>
    private async Task<IViewComponentResult> DetailAsync(LogViewerWidgetConfiguration config, long logId, CancellationToken ct)
    {
        // An entry of another site is shown as one that doesn't exist.
        var entry = await _logs.GetAsync(logId, ct);
        if (VisibleSiteId is { } site && entry?.Entry.SiteId != site)
            entry = null;
        var vm = new LogDetailViewModel
        {
            Entry = entry,
            ListUrl = DisplayModeFor(config) == WidgetDisplayMode.List ? ListUrl(config) : string.Empty,
        };

        var single = new LogViewerWidgetConfiguration
        {
            ViewName = config.ViewName,
            ZoneItemNodeId = config.ZoneItemNodeId,
            Metadata = new WidgetMetadata
            {
                DisplayMode = WidgetDisplayMode.Single,
                AdminLabel = config.Metadata.AdminLabel,
                AdminNote = config.Metadata.AdminNote,
                CssClass = config.Metadata.CssClass,
                AnchorId = config.Metadata.AnchorId,
            },
        };
        return ModeView(single, vm);
    }

    /// <summary>
    /// The Logs page URL: the matched route's literal prefix, without the trailing <c>/entry</c> segment when the
    /// request is this item's own <c>entry/{logId}</c> route.
    /// </summary>
    private string ListUrl(LogViewerWidgetConfiguration config)
    {
        if (HttpContext.Items[RouteDataItemKey] is not CMSRouteDTO route)
            return string.Empty;

        var braceIdx = route.Pattern.IndexOf('{');
        var prefix = (braceIdx >= 0 ? route.Pattern[..braceIdx] : route.Pattern).TrimEnd('/');
        var detailSuffix = "/" + LogViewerRoutes.DetailSegment;
        return IsOwnWidgetRoute(config) && prefix.EndsWith(detailSuffix, StringComparison.OrdinalIgnoreCase)
            ? prefix[..^detailSuffix.Length]
            : prefix;
    }

    private long? RouteLogId()
        => ViewContext.RouteData.Values.TryGetValue(LogViewerRoutes.LogIdRouteValue, out var value)
           && long.TryParse(value?.ToString(), out var id)
            ? id
            : null;

    string IRoutableViewComponent.ComponentName => "LogViewer";

    Task<IReadOnlyList<CMSRouteDTO>> IRoutableViewComponent.GenerateRoutesAsync(
        string parentRoute, Guid contentZoneItemNodeId, WidgetDisplayMode displayMode, CancellationToken ct)
    {
        // Both modes own the entry route: a List's rows link to {page}/entry/{id} and the List renders the entry
        // there itself. The constraint is inline: CMSRouteService parses it from the pattern text.
        var route = new CMSRouteDTO
        {
            Pattern = $"{LogViewerRoutes.DetailSegment}/{{{LogViewerRoutes.LogIdRouteValue}:long}}",
            OwningContentNodeId = contentZoneItemNodeId,
            OwningContentType = "LogViewerWidget",
            Order = 1,
        };

        return Task.FromResult<IReadOnlyList<CMSRouteDTO>>([route]);
    }
}
