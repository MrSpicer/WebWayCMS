using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Pages;

namespace WebWayCMS.Routing;

public class CMSRouteTransformer : DynamicRouteValueTransformer
{
    public const string PageDataItemKey = "CMS:PageData";
    public const string PageConfigItemKey = "CMS:PageConfig";
    /// <summary>The <c>HttpContext.Items</c> key holding the matched <see cref="CMSRouteDTO"/>.</summary>
    public const string RouteDataItemKey = "CMS:RouteData";

    /// <summary>
    /// The <c>HttpContext.Items</c> key set when the matched page is not found because the visitor may not view it
    /// (<see cref="IContentPermissionFilters.WasRefused"/>): an anonymous visitor is then asked to sign in.
    /// </summary>
    public const string RefusedPageItemKey = "CMS:RefusedPage";

    private readonly ICMSRouteService _routeService;
    private readonly IPageControllerRegistry _registry;
    private readonly IContentStore<PageDTO> _pageStore;
    private readonly IPageSetSnapshotSource? _snapshots;
    private readonly IContentStore<PageLayoutDTO>? _layoutStore;
    private readonly ISiteContext? _siteContext;

    private readonly CmsDeploymentOptions _deploymentOptions;
    private readonly IItemPermissions? _items;
    private readonly IContentPermissionFilters? _readFilters;

    public CMSRouteTransformer(
        ICMSRouteService routeService,
        IPageControllerRegistry registry,
        IContentStore<PageDTO> pageStore,
        CmsDeploymentOptions deploymentOptions,
        IContentStore<PageLayoutDTO>? layoutStore = null,
        ISiteContext? siteContext = null,
        IPageSetSnapshotSource? snapshots = null,
        IItemPermissions? items = null,
        IContentPermissionFilters? readFilters = null)
    {
        _routeService = routeService ?? throw new ArgumentNullException(nameof(routeService));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _pageStore = pageStore ?? throw new ArgumentNullException(nameof(pageStore));
        // Required, so a host that never registered the deployment mode fails at resolution
        // instead of silently serving drafts.
        _deploymentOptions = deploymentOptions ?? throw new ArgumentNullException(nameof(deploymentOptions));
        // Optional: without it no page layout previews (a host that registered no page layout store).
        _layoutStore = layoutStore;
        // Optional: without it a request reads the default variant only (tests, a bare host).
        _siteContext = siteContext;
        // Optional: without it (no page history installed) a history preview URL is not found.
        _snapshots = snapshots;
        // Optional: without the permission rules nobody previews a draft or a history entry.
        _items = items;
        // Optional: without it a page the visitor may not view is a plain 404.
        _readFilters = readFilters;
    }

    public override async ValueTask<RouteValueDictionary> TransformAsync(
        HttpContext httpContext, RouteValueDictionary values)
    {
        var path = httpContext.Request.Path.Value;

        if (string.IsNullOrEmpty(path))
            path = "/";
        path = path.ToLowerInvariant();
        if (path.Length > 1 && path.EndsWith('/'))
            path = path.TrimEnd('/');

        // A non-default enabled culture's first segment is a URL prefix: strip it and remember the culture for the
        // resolver. A reserved path behind the prefix (/fr-ca/wadmin, …) is a 404, never stripped into the site.
        if (TryStripCulture(httpContext, path, out var culture, out var strippedPath))
        {
            if (CmsReservedPaths.IsReserved(strippedPath))
                return null!;
            httpContext.Items[CmsRequestCulture.ItemKey] = culture;
            path = strippedPath;
        }

        var previewNodeId = TryParsePreviewNodeId(path);
        if (previewNodeId.HasValue)
        {
            ApplyPreviewCulture(httpContext);
            return (await ResolvePreviewAsync(httpContext, previewNodeId.Value)) ?? null!;
        }

        var historyPreview = TryParseHistoryPreview(path);
        if (historyPreview.HasValue)
        {
            // The entry's own variant decides the read (ResolveHistoryPreviewAsync), not the query.
            return (await ResolveHistoryPreviewAsync(httpContext, historyPreview.Value.PageNodeId, historyPreview.Value.EntryId)) ?? null!;
        }

        var match = await _routeService.MatchRouteAsync(path);
        if (match == null)
            return null!;

        var route = match.Route;

        var defaults = TryDeserialize<Dictionary<string, string>>(route.DefaultsJson)
            ?? new Dictionary<string, string>();

        if (!defaults.TryGetValue("controller", out var controllerName))
            return null!;

        var isCodeBased = string.Equals(route.OwningContentType, "CodeBased", StringComparison.OrdinalIgnoreCase);

        if (!isCodeBased)
        {
            PageDTO? page = null;

            // A route that names its page renders only while that page is visible: a page hidden by
            // containment (e.g. under an unpublished parent) is a 404, never the bare controller.
            if (route.OwningContentType == "Page" && route.OwningContentNodeId.HasValue)
            {
                page = await _pageStore.GetAsync(route.OwningContentNodeId.Value);
                if (page == null)
                    return NotFound(httpContext, route.OwningContentNodeId.Value);
            }
            else
            {
                var dataTokens = TryDeserialize<Dictionary<string, string>>(route.DataTokensJson);
                if (dataTokens != null
                    && dataTokens.TryGetValue("ParentPageNodeId", out var pageNodeStr)
                    && Guid.TryParse(pageNodeStr, out var pageNodeId))
                {
                    page = await _pageStore.GetAsync(pageNodeId);
                    if (page == null)
                        return NotFound(httpContext, pageNodeId);
                }
            }

            if (page != null)
            {
                if (await StashPageControllerContextAsync(httpContext, page, httpContext.RequestAborted) == null)
                    return null!;
            }
            else
            {
                var controllerInfo = await _registry.GetByNameAsync(controllerName, httpContext.RequestAborted);
                if (controllerInfo == null)
                    return null!;
                if (controllerInfo.ConfigurationType != null)
                    httpContext.Items[PageConfigItemKey] =
                        DeserializeConfig(null, controllerInfo.ConfigurationType, null);
            }
        }

        httpContext.Items[RouteDataItemKey] = route;

        var routeValues = new RouteValueDictionary
        {
            { "controller", controllerName },
            { "action", defaults.GetValueOrDefault("action", "Index") }
        };

        foreach (var kvp in match.RouteValues)
        {
            routeValues[kvp.Key] = kvp.Value;
        }

        return routeValues;
    }

    /// <summary>No match; marks the request when the page exists but the visitor may not view it.</summary>
    private RouteValueDictionary NotFound(HttpContext httpContext, Guid pageNodeId)
    {
        if (_readFilters?.WasRefused(pageNodeId) == true)
            httpContext.Items[RefusedPageItemKey] = true;
        return null!;
    }

    private async Task<PageControllerInfo?> StashPageControllerContextAsync(HttpContext httpContext, PageDTO page, CancellationToken ct)
    {
        var controllerInfo = await _registry.GetByNameAsync(page.ControllerName, ct);
        if (controllerInfo == null)
            return null;

        httpContext.Items[PageDataItemKey] = page;

        if (controllerInfo.ConfigurationType != null)
        {
            httpContext.Items[PageConfigItemKey] =
                DeserializeConfig(page.ConfigurationJson, controllerInfo.ConfigurationType, page.Version.EffectiveRelations());
        }

        return controllerInfo;
    }

    /// <summary>
    /// When the path's first segment is an enabled non-default culture of the current site, strips it and returns the
    /// culture and the remaining path; otherwise returns false and leaves the path alone.
    /// </summary>
    private bool TryStripCulture(HttpContext httpContext, string path, out string culture, out string strippedPath)
    {
        culture = string.Empty;
        strippedPath = path;

        if (_siteContext == null)
            return false;

        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || !IsEnabledNonDefaultCulture(segments[0]))
            return false;

        culture = segments[0];
        strippedPath = segments.Length == 1 ? "/" : "/" + string.Join('/', segments.Skip(1));
        return true;
    }

    /// <summary>
    /// Cultures are enabled per site; only a non-default public one is a URL prefix (the default's URLs are bare, and
    /// an admin-only culture's prefix is never stripped, so its paths stay a 404). Callers hold a site context (they
    /// check for one first).
    /// </summary>
    private bool IsEnabledNonDefaultCulture(string segment)
        => _siteContext!.Cultures.Any(c => !c.IsDefault && c.IsPublic
            && string.Equals(c.Culture, segment, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A preview may name a culture (<c>?culture=</c>) and a segment (<c>?segment=</c>). It reads that variant's
    /// chain and, so draft lookups (which use the write variant) return the variant's draft, opens the write scope
    /// for the request.
    /// </summary>
    private void ApplyPreviewCulture(HttpContext httpContext)
    {
        if (_siteContext == null)
            return;

        var requested = SiteCultures.Normalize(httpContext.Request.Query["culture"].FirstOrDefault());
        var culture = httpContext.Items[CmsRequestCulture.ItemKey] as string ?? string.Empty;
        if (requested != null && SiteCultures.ResolveVariantCulture(requested, _siteContext.Cultures) is { } resolved)
        {
            culture = resolved;
            if (culture.Length > 0)
                httpContext.Items[CmsRequestCulture.ItemKey] = culture;
            else
                httpContext.Items.Remove(CmsRequestCulture.ItemKey);
        }

        var segment = ContentSegments.Normalize(httpContext.Request.Query["segment"].FirstOrDefault()) ?? string.Empty;
        var variant = new ContentVariant(culture, segment);
        if (variant == ContentVariant.Default)
            return;

        if (culture.Length > 0)
            httpContext.Items[CmsRequestCulture.ItemKey] = culture;
        // Draft lookups use the write variant; pin them to the previewed variant for this whole request (the
        // transformer's own async flow ends before the controller runs, so an ambient scope set here would not last).
        ContentVariantScope.PinRequest(httpContext, variant);
    }

    private static Guid? TryParsePreviewNodeId(string path)
    {
        const string prefix = "/_preview/";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var nodeIdSegment = path[prefix.Length..];
        if (nodeIdSegment.Contains('/'))
            return null;

        return Guid.TryParse(nodeIdSegment, out var nodeId) ? nodeId : null;
    }

    private async Task<RouteValueDictionary?> ResolvePreviewAsync(HttpContext httpContext, Guid nodeId)
    {
        // Preview is an admin-mode feature: a rendering-only host never seeds the Admin/Editor roles
        // and has no admin pipeline around the mixed draft/published render it would produce.
        if (!_deploymentOptions.IsAdminMode)
            return null;

        var user = httpContext.User;
        if (user?.Identity?.IsAuthenticated != true)
            return null;

        // A draft is shown to whoever may view the page's (or layout's) draft.
        if (_items == null
            || !await _items.AllowsAsync(user, ContentPermissions.View, nodeId, ContentVersionState.Draft, httpContext.RequestAborted))
            return null;

        var page = await _pageStore.GetCurrentDraftAsync(nodeId);
        if (page == null)
        {
            // A page layout previews on its own: its file with a placeholder body, its zones read as drafts.
            var layout = _layoutStore == null ? null : await _layoutStore.GetCurrentDraftAsync(nodeId);
            if (layout == null)
                return null;

            PreviewConstants.MarkDraftRequest(httpContext);
            return StashLayoutPreview(httpContext, layout, $"/_preview/{nodeId}");
        }

        if (await StashPageControllerContextAsync(httpContext, page, httpContext.RequestAborted) == null)
            return null;

        // Drafts for the zones/widgets rendered inside this page — this request only, never site-wide.
        PreviewConstants.MarkDraftRequest(httpContext);

        httpContext.Items[RouteDataItemKey] = new CMSRouteDTO
        {
            Pattern = $"/_preview/{nodeId}",
            OwningContentType = "Page",
            OwningContentNodeId = nodeId
        };

        return new RouteValueDictionary
        {
            { "controller", page.ControllerName },
            { "action", "Index" }
        };
    }

    /// <summary>
    /// A page-history preview reads in the variant its entry belongs to, whatever culture the admin selected or the
    /// link named: the entry's culture marks the request (its chain falls back like the live <c>/{culture}</c> URL)
    /// and a non-default variant is pinned, so the read context starts with the entry's segment and the captured
    /// items match it.
    /// </summary>
    private static void ApplyEntryVariant(HttpContext httpContext, PageSetSnapshotReference entry)
    {
        if (entry.Variant.Culture.Length > 0)
            httpContext.Items[CmsRequestCulture.ItemKey] = entry.Variant.Culture;
        else
            httpContext.Items.Remove(CmsRequestCulture.ItemKey);

        if (entry.Variant != ContentVariant.Default)
            ContentVariantScope.PinRequest(httpContext, entry.Variant);
    }

    /// <summary>Parses <c>/_preview/{pageNodeId}/history/{entryId}</c>.</summary>
    private static (Guid PageNodeId, Guid EntryId)? TryParseHistoryPreview(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 4
            || !string.Equals("/" + segments[0], PreviewConstants.PathPrefix, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(segments[2], PreviewConstants.HistorySegment, StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParse(segments[1], out var pageNodeId)
            || !Guid.TryParse(segments[3], out var entryId))
            return null;

        return (pageNodeId, entryId);
    }

    /// <summary>
    /// Renders a page as one page-history entry captured it: the page and its zone items read the
    /// captured versions, everything else reads published. Admins only (admin mode), like the
    /// page-history screens that link here.
    /// </summary>
    private async Task<RouteValueDictionary?> ResolveHistoryPreviewAsync(HttpContext httpContext, Guid pageNodeId, Guid entryId)
    {
        var ct = httpContext.RequestAborted;
        if (_snapshots == null || !_deploymentOptions.IsAdminMode)
            return null;

        var user = httpContext.User;
        // Page history is for whoever may restore the page.
        if (user?.Identity?.IsAuthenticated != true || _items == null
            || !await _items.AllowsAsync(user, ContentPermissions.Restore, pageNodeId, ct: ct))
            return null;

        var entry = await _snapshots.FindAsync(entryId, ct);
        if (entry == null || entry.RootNodeId != pageNodeId)
            return null;
        ApplyEntryVariant(httpContext, entry);

        // The entry's FKs keep its page (or layout) version alive for as long as the entry exists; a null would be
        // a broken invariant — fall back to the not-found path rather than crash the request.
        var page = await _pageStore.GetVersionAsync(entry.RootVersionId, ct);
        if (page == null)
        {
            var layout = _layoutStore == null ? null : await _layoutStore.GetVersionAsync(entry.RootVersionId, ct);
            if (layout == null)
                return null;

            var layoutSnapshot = await _snapshots.GetReadSnapshotAsync(entryId, ct);
            if (layoutSnapshot == null)
                return null;
            PreviewConstants.MarkSnapshotRequest(httpContext, layoutSnapshot);
            return StashLayoutPreview(httpContext, layout,
                $"{PreviewConstants.PathPrefix}/{pageNodeId}/{PreviewConstants.HistorySegment}/{entryId}");
        }
        if (await StashPageControllerContextAsync(httpContext, page, httpContext.RequestAborted) == null)
            return null;

        var readSnapshot = await _snapshots.GetReadSnapshotAsync(entryId, ct);
        if (readSnapshot == null)
            return null;
        PreviewConstants.MarkSnapshotRequest(httpContext, readSnapshot);

        httpContext.Items[RouteDataItemKey] = new CMSRouteDTO
        {
            Pattern = $"{PreviewConstants.PathPrefix}/{pageNodeId}/{PreviewConstants.HistorySegment}/{entryId}",
            OwningContentType = "Page",
            OwningContentNodeId = pageNodeId
        };

        return new RouteValueDictionary
        {
            { "controller", page.ControllerName },
            { "action", "Index" }
        };
    }

    /// <summary>Dispatches a page layout preview: the layout version for the preview controller, and the route.</summary>
    private static RouteValueDictionary StashLayoutPreview(HttpContext httpContext, PageLayoutDTO layout, string pattern)
    {
        httpContext.Items[PreviewConstants.LayoutPreviewItemKey] = layout;
        httpContext.Items[RouteDataItemKey] = new CMSRouteDTO
        {
            Pattern = pattern,
            OwningContentType = "PageLayout",
            OwningContentNodeId = layout.Version.NodeId
        };

        return new RouteValueDictionary
        {
            { "controller", PreviewConstants.LayoutPreviewController },
            { "action", "Index" }
        };
    }

    private static T? TryDeserialize<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
            return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json,
                CmsJson.CaseInsensitive);
        }
        catch
        {
            return null;
        }
    }

    private static object DeserializeConfig(string? json, Type configurationType, IEnumerable<ContentRelation>? relations)
    {
        object config;
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
            config = Activator.CreateInstance(configurationType)!;
        else
        {
            try
            {
                config = JsonSerializer.Deserialize(json, configurationType,
                    CmsJson.CaseInsensitive)
                    ?? Activator.CreateInstance(configurationType)!;
            }
            catch
            {
                config = Activator.CreateInstance(configurationType)!;
            }
        }

        if (relations != null)
        {
            RelationProperties.Write(
                config,
                relations.Select(r => new RelationValue(r.Name, r.TargetNodeId, r.Ordinal, r.Qualifier)),
                RelationProperties.ConfigPrefix);
        }
        return config;
    }
}
