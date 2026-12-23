using System.Text.Json;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Slugs;
using WebWayCMS.Forms;
using WebWayCMS.Interfaces;
using WebWayCMS.Mapping;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Shared;
using WebWayCMS.Pages;
using WebWayCMS.Services;
using WebWayCMS.Services.Themes;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Page;

/// <summary>The page admin screens: the Pages list and tree, the Parent Page picker and preview. Writes go through <see cref="PageModel"/>.</summary>
public sealed class PageAdminHandler : AdminCrudModel<PageDTO>
{
    private readonly IPageReader _reader;
    private readonly PageRegistryHandler _registryHandler;
    private readonly ICMSRouteService _routeService;
    private readonly IPageSetService _pageSets;
    private readonly IContentReadContext? _readContext;
    private readonly ISiteContext? _siteContext;

    public PageAdminHandler(
        PageModel writes,
        IContentStore<PageDTO> store,
        IPageReader reader,
        IPageControllerRegistry registry,
        IViewDiscoveryService viewDiscovery,
        ICMSRouteService routeService,
        IPageSetService pageSets,
        IContentVariantScope? variantScope = null,
        IContentReadContext? readContext = null,
        ISiteContext? siteContext = null,
        IThemeViewDiscovery? themeViews = null)
        : base(writes, store, variantScope)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _routeService = routeService ?? throw new ArgumentNullException(nameof(routeService));
        _pageSets = pageSets ?? throw new ArgumentNullException(nameof(pageSets));
        _readContext = readContext;
        _siteContext = siteContext;
        _registryHandler = new PageRegistryHandler(
            registry ?? throw new ArgumentNullException(nameof(registry)),
            viewDiscovery ?? throw new ArgumentNullException(nameof(viewDiscovery)),
            themeViews);
    }

    public override string IndexViewPath => "~/Views/AdminPage/Pages.cshtml";

    public override string UpsertViewPath => "~/Views/AdminPage/PageUpsert.cshtml";

    public override IAdminRegistryHandler? RegistryHandler => _registryHandler;

    public override bool SupportsPreview => true;

    /// <summary>
    /// The admin Pages list: one page of the root pages (no parent page; newest first), each with its whole subtree
    /// of child pages, as a URL tree. <see cref="ListPaging.Total"/> counts root pages.
    /// </summary>
    public async Task<PageIndexViewModel> GetAdminPageIndexAsync(int skip, int take, CancellationToken ct = default)
    {
        var roots = VariantScope.Current == ContentVariant.Default
            ? await Store.FindCurrentDraftsWithoutRelationPageAsync(PageModel.ParentRelation, skip, take, ct)
            : await Store.FindCurrentDraftsWithoutRelationInChainPageAsync(PageModel.ParentRelation, skip, take, ct);
        var pages = await WithSubtreesAsync(roots.Items, ct);
        var allRoutes = await _routeService.GetAllRoutesAsync(ct);
        var activeRoutes = PageTreeBuilder.OrderRoutesForRead(_readContext, allRoutes);
        var publishedNodeIds = await Store.GetPublishedNodeIdsAsync(ct) ?? [];
        var pendingPages = await _pageSets.GetPagesWithUnpublishedChangesAsync(
            pages.Select(p => p.Version.Node.Id), ct) ?? [];
        // The selected culture's own route rows, so a published row's View link opens that language's URL
        // (its translated slug) instead of the default language's page.
        // An admin-only culture has no public URLs (its prefix is a 404), so its View link is the default URL.
        var viewCulture = VariantScope.Current.Culture;
        if (viewCulture.Length > 0
            && _siteContext?.Cultures.FirstOrDefault(c => string.Equals(c.Culture, viewCulture, StringComparison.OrdinalIgnoreCase)) is { IsPublic: false })
            viewCulture = string.Empty;
        var cultureRoutes = viewCulture.Length == 0
            ? []
            : allRoutes
                .Where(r => r.OwningContentType == "Page" && r.OwningContentNodeId.HasValue
                            && string.Equals(r.Culture, viewCulture, StringComparison.OrdinalIgnoreCase))
                .GroupBy(r => r.OwningContentNodeId!.Value)
                .ToDictionary(g => g.Key, g => g.First().Pattern);
        return new PageIndexViewModel
        {
            Pages = PageTreeBuilder.BuildTree(pages, activeRoutes, publishedNodeIds, pendingPages, viewCulture, cultureRoutes),
            Paging = ListPaging.Of(roots),
        };
    }

    /// <summary><paramref name="roots"/> plus their child pages at every depth (one query per level; a parent cycle stops).</summary>
    private async Task<List<PageDTO>> WithSubtreesAsync(IReadOnlyList<PageDTO> roots, CancellationToken ct)
    {
        var pages = roots.ToList();
        var seen = pages.Select(p => p.Version.Node.Id).ToHashSet();
        var level = seen.ToList();
        while (level.Count > 0)
        {
            var children = (VariantScope.Current == ContentVariant.Default
                    ? await Store.FindCurrentDraftsRelatedToAnyAsync(PageModel.ParentRelation, level, ct)
                    : await Store.FindCurrentDraftsRelatedToAnyInChainAsync(PageModel.ParentRelation, level, ct))
                .Where(c => seen.Add(c.Version.Node.Id))
                .ToList();
            pages.AddRange(children);
            level = children.Select(c => c.Version.Node.Id).ToList();
        }
        return pages;
    }

    // IAdminCrudHandler members
    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => await _reader.GetPageIndexAsync(ct);

    /// <summary>The admin Pages list (<see cref="GetAdminPageIndexAsync"/>), paged by root page.</summary>
    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        return await GetAdminPageIndexAsync(skip, take, ct);
    }

    public override Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default)
        => GetPickerListAsync(null, ct);

    /// <summary>One page of the picker list (<c>{ id, title, path }</c>, parent first), paged in memory so it keeps the paths.</summary>
    public override async Task<ContentPage<object>> GetApiListPageAsync(int skip, int take, CancellationToken ct = default)
        => ContentPage<object>.From(await GetPickerListAsync(null, ct, includeFallback: false), skip, take);

    public override Task<IEnumerable<object>> GetApiListExcludingSubtreeAsync(Guid excludeSubtreeOf, CancellationToken ct = default)
        => GetPickerListAsync(excludeSubtreeOf, ct);

    /// <summary>
    /// Every page at every depth as <c>{ id, title, path }</c>, parent first and siblings by path, so the
    /// Parent Page picker offers nested pages and tells same-titled ones apart. Built from the current
    /// drafts and their parent relation (not the URL tree, which merges pages sharing a path), and leaving
    /// out <paramref name="excludeSubtreeOf"/> and its descendants, which can't become its parent.
    /// </summary>
    private async Task<IEnumerable<object>> GetPickerListAsync(Guid? excludeSubtreeOf, CancellationToken ct, bool includeFallback = true)
    {
        var pages = VariantScope.Current == ContentVariant.Default || !includeFallback
            ? await Store.GetAllCurrentDraftsAsync(ct)
            : await Store.GetAllCurrentDraftsInChainAsync(ct);
        var routeMap = (await _routeService.GetAllRoutesAsync(ct))
            .Where(r => r.OwningContentType == "Page" && r.OwningContentNodeId.HasValue)
            // The admin lists the default culture's path, never a translation's.
            .OrderBy(r => r.Culture.Length == 0 ? 0 : 1)
            .GroupBy(r => r.OwningContentNodeId!.Value)
            .ToDictionary(g => g.Key, g => g.First());
        var paths = PageTreeBuilder.BuildPageRouteMap(pages, routeMap);

        var byPath = pages.OrderBy(p => paths[p.Version.Node.Id], StringComparer.OrdinalIgnoreCase).ToList();
        var ids = pages.Select(p => p.Version.Node.Id).ToHashSet();
        var children = byPath
            .Where(p => PageTreeBuilder.ParentOf(p) is { } parent && ids.Contains(parent))
            .GroupBy(p => PageTreeBuilder.ParentOf(p)!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        // Pre-order walk from the roots (no parent, or a parent that is gone). Pages caught in a parent
        // cycle are reachable from no root, so a second pass walks from each page not yet listed.
        var ordered = new List<PageDTO>();
        var seen = new HashSet<Guid>();
        var roots = byPath.Where(p => !(PageTreeBuilder.ParentOf(p) is { } parent && ids.Contains(parent)));
        foreach (var start in roots.Concat(byPath))
        {
            var stack = new Stack<PageDTO>([start]);
            while (stack.Count > 0)
            {
                var page = stack.Pop();
                if (!seen.Add(page.Version.Node.Id))
                    continue;
                ordered.Add(page);
                foreach (var child in Enumerable.Reverse(children.GetValueOrDefault(page.Version.Node.Id) ?? []))
                    stack.Push(child);
            }
        }

        var excluded = excludeSubtreeOf is { } root ? SubtreeOf(root, children) : [];
        var variant = VariantScope.Current;
        return ordered
            .Where(p => !excluded.Contains(p.Version.Node.Id))
            // A page with no version in the selected variant shows its fallback, marked "Not translated".
            .Select(p => (object)new
            {
                id = p.Version.Node.Id,
                title = p.Version.Title + VariantRowLabels.FallbackSuffix(
                    new ContentVariant(p.Version.Culture, p.Version.Segment), variant),
                path = paths[p.Version.Node.Id],
            })
            .ToList();
    }

    /// <summary>The page and its descendants through the parent relation (a cycle counts each page once).</summary>
    private static HashSet<Guid> SubtreeOf(Guid root, Dictionary<Guid, List<PageDTO>> children)
    {
        var subtree = new HashSet<Guid> { root };
        var queue = new Queue<Guid>([root]);
        while (queue.Count > 0)
        {
            foreach (var child in children.GetValueOrDefault(queue.Dequeue()) ?? [])
            {
                if (subtree.Add(child.Version.Node.Id))
                    queue.Enqueue(child.Version.Node.Id);
            }
        }
        return subtree;
    }
}
