using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Admin.Slots;
using WebWayCMS.Admin.Partials;
using WebWayCMS.Admin.Variants;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.PageLayout;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Controllers.Admin;

[RequirePermission(KernelPermissions.UseAdmin)]
[Route("wadmin/contentzones")]
public class AdminContentZoneController : Controller
{
    private readonly IContentZoneReader _model;
    private readonly IWidgetRegistry _registry;
    private readonly IContentStore<PageDTO> _pageStore;
    private readonly IPageSetService _pageSets;
    private readonly IContentStore<PageLayoutDTO> _layoutStore;
    private readonly ISiteService _sites;
    private readonly ISiteContext _siteContext;
    private readonly IContentVariantScope? _variantScope;
    private readonly IPageThemeResolver? _pageThemes;
    private readonly IReadOnlyList<IAdminScreenObserver> _observers;
    private readonly IItemPermissions? _items;

    /// <param name="observers">What modules learn from an editing screen opening; none (unit tests) shows no presence.</param>
    /// <param name="items">Whether the user may view what an editor shows; null (unit tests) checks nothing.</param>
    public AdminContentZoneController(
        IContentZoneReader model,
        IWidgetRegistry registry,
        IContentStore<PageDTO> pageStore,
        IPageSetService pageSets,
        IContentStore<PageLayoutDTO> layoutStore,
        ISiteService sites,
        ISiteContext siteContext,
        IEnumerable<IAdminScreenObserver>? observers = null,
        IContentVariantScope? variantScope = null,
        IPageThemeResolver? pageThemes = null,
        IItemPermissions? items = null)
    {
        _items = items;
        _observers = observers?.ToList() ?? [];
        _pageThemes = pageThemes;
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _pageStore = pageStore ?? throw new ArgumentNullException(nameof(pageStore));
        _pageSets = pageSets ?? throw new ArgumentNullException(nameof(pageSets));
        _layoutStore = layoutStore ?? throw new ArgumentNullException(nameof(layoutStore));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _variantScope = variantScope;
    }

    /// <summary>Tells the modules that the editing screen opens; before it loads, so they miss no change made meanwhile.</summary>
    private async Task OpeningAsync(string contentType, Guid nodeId, EditorScreen screen, CancellationToken ct)
    {
        foreach (var observer in _observers)
            await observer.OpeningAsync(new AdminScreen(contentType, nodeId, screen), this, ct);
    }

    /// <summary>
    /// Whether the user may view <paramref name="nodeId"/>. One they may not is answered as missing, and before any observer
    /// hears of the screen. The widgets inside are narrowed by the zone reads themselves.
    /// </summary>
    private async Task<bool> MayViewAsync(Guid nodeId, CancellationToken ct)
        => _items == null || await _items.AllowsAsync(User, ContentPermissions.View, nodeId, ct: ct);

    /// <summary>
    /// Edits one zone. The editor writes current drafts (and checks each write against the version it
    /// rendered), so it reads drafts too — a page-owned zone's pending items would otherwise render
    /// their published version and every save would be rejected as stale.
    /// </summary>
    [HttpGet("zone-edit/{id:guid}")]
    public async Task<IActionResult> ZoneEdit(Guid id, CancellationToken ct)
    {
        // A zone is part of its page or page layout and follows its rights.
        var root = await _model.GetParentPageNodeForZoneAsync(id, ct);
        if (!await MayViewAsync(root ?? id, ct)) return NotFound();

        PreviewConstants.MarkDraftRequest(HttpContext);

        await OpeningAsync("contentzones", id, EditorScreen.Zone, ct);
        var zone = await _model.GetViewModelByIdAsync(id, ct);
        if (zone == null) return NotFound();

        if (_pageThemes != null)
            zone.Theme = await _pageThemes.ResolvePageThemeAsync(root, ct: ct);
        ViewData["ZoneId"] = id;
        return View("~/Views/AdminContentZone/ZoneEdit.cshtml", zone);
    }

    /// <summary>
    /// The page zone editor: every zone assigned to the page, editable on one screen. Zone items in a
    /// page's zones are drafts until the page is published, so this request reads drafts.
    /// </summary>
    [HttpGet("page/{pageNodeId:guid}")]
    public async Task<IActionResult> PageZones(Guid pageNodeId, CancellationToken ct)
    {
        if (!await MayViewAsync(pageNodeId, ct)) return NotFound();

        await OpeningAsync("pages", pageNodeId, EditorScreen.PageZones, ct);
        var page = await _pageStore.GetCurrentDraftAsync(pageNodeId, ct);
        if (page == null) return await NotInVariantAsync(_pageStore, "pages", pageNodeId, isLayout: false, ct);

        var versions = await _pageStore.GetAllVersionsAsync(pageNodeId, ct);
        var layoutNodeId = page.Version.TargetOf(ContentRelationRegistry.ConfigPrefix + nameof(PageConfiguration.PageLayoutNodeId))
            ?? await SiteDefaultLayoutAsync(ct);
        return await RootEditorAsync(pageNodeId, page.Version.Title, "pages",
            IsPublishedInVariant(versions), layoutNodeId, ct);
    }

    /// <summary>
    /// The page layout zone editor: the zones of the layout's layout file (<c>layout: true</c> zones), drafts until
    /// the layout is published. Same screen as the page zone editor.
    /// </summary>
    [HttpGet("layout/{layoutNodeId:guid}")]
    public async Task<IActionResult> LayoutZones(Guid layoutNodeId, CancellationToken ct)
    {
        if (!await MayViewAsync(layoutNodeId, ct)) return NotFound();

        await OpeningAsync(PageLayoutModel.ContentTypeKey, layoutNodeId, EditorScreen.LayoutZones, ct);
        var layout = await _layoutStore.GetCurrentDraftAsync(layoutNodeId, ct);
        if (layout == null)
            return await NotInVariantAsync(_layoutStore, PageLayoutModel.ContentTypeKey, layoutNodeId, isLayout: true, ct);

        var versions = await _layoutStore.GetAllVersionsAsync(layoutNodeId, ct);
        return await RootEditorAsync(layoutNodeId, layout.Version.Title, PageLayoutModel.ContentTypeKey,
            IsPublishedInVariant(versions), null, ct);
    }

    /// <summary>Whether the root is live in the selected variant (another language's publish does not make it live here).</summary>
    private bool IsPublishedInVariant<T>(IReadOnlyCollection<T> versions) where T : IVersionedContent
    {
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        return versions.Any(v => v.Version.State == ContentVersionState.Published
                              && v.Version.Culture == variant.Culture
                              && v.Version.Segment == variant.Segment);
    }

    private async Task<IActionResult> RootEditorAsync(
        Guid rootNodeId, string title, string contentType, bool isPublished, Guid? layoutNodeId, CancellationToken ct)
    {
        PreviewConstants.MarkDraftRequest(HttpContext);

        var pending = (await _pageSets.GetPagesWithUnpublishedChangesAsync([rootNodeId], ct)).Contains(rootNodeId);
        var vm = new PageZonesEditViewModel
        {
            PageNodeId = rootNodeId,
            PageTitle = title,
            ContentType = contentType,
            LayoutNodeId = layoutNodeId,
            IsPublished = isPublished,
            HasPendingChanges = pending,
            // Discard returns the root to what is live, so it is offered only for a live one with changes.
            HasPendingZoneChanges = isPublished && pending,
            Slots = await _model.GetPageZoneSlotsAsync(rootNodeId, ct),
            UnplacedCandidates = await _model.GetUnplacedCandidatesAsync(rootNodeId, ct),
            Theme = _pageThemes == null ? null : await _pageThemes.ResolvePageThemeAsync(rootNodeId, isLayout: string.Equals(contentType, "pagelayouts", StringComparison.OrdinalIgnoreCase), ct: ct)
        };

        return View("~/Views/AdminContentZone/PageZonesEdit.cshtml", vm);
    }

    /// <summary>
    /// The answer for a page or layout with no current draft in the selected variant: a notice with a button to its
    /// edit form (which starts the variant) when it exists in the default variant, else 404.
    /// </summary>
    private async Task<IActionResult> NotInVariantAsync<TDto>(
        IContentStore<TDto> store, string contentType, Guid nodeId, bool isLayout, CancellationToken ct)
        where TDto : class, IVersionedContent
    {
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        if (variant == ContentVariant.Default)
            return NotFound();

        TDto? fallback;
        using (_variantScope!.Use(ContentVariant.Default))
            fallback = await store.GetCurrentDraftAsync(nodeId, ct);
        if (fallback == null)
            return NotFound();

        return View("~/Views/AdminContentZone/NotInVariant.cshtml", new NotInVariantModel(
            contentType, nodeId, fallback.Version.Title, isLayout, variant.Culture.Length > 0,
            variant.Segment.Length > 0 ? variant.Segment : null));
    }

    private async Task<Guid?> SiteDefaultLayoutAsync(CancellationToken ct)
        => _siteContext.SiteId is { } siteId ? (await _sites.GetAsync(siteId, ct))?.DefaultPageLayoutNodeId : null;

    /// <summary>
    /// Returns the page and its zones to what is live, as new drafts recorded in page history (so the
    /// discard itself can be undone from there).
    /// </summary>
    [HttpPost("page/{pageNodeId:guid}/discard")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DiscardPageZones(Guid pageNodeId, CancellationToken ct)
    {
        var (success, errorMessage) = await _pageSets.DiscardUnpublishedChangesAsync(pageNodeId, ct);
        if (!success)
            TempData.FlashError(errorMessage);

        return RedirectWithVariant(nameof(PageZones), new { pageNodeId });
    }

    /// <summary>Returns the page layout and its zones to what is live (recorded in page history, so it can be undone).</summary>
    [HttpPost("layout/{layoutNodeId:guid}/discard")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DiscardLayoutZones(Guid layoutNodeId, CancellationToken ct)
    {
        var (success, errorMessage) = await _pageSets.DiscardUnpublishedChangesAsync(layoutNodeId, ct);
        if (!success)
            TempData.FlashError(errorMessage);

        return RedirectWithVariant(nameof(LayoutZones), new { layoutNodeId });
    }

    /// <summary>Redirects keeping the editor's segment, and the culture query when the posted culture differs from the cookie.</summary>
    private IActionResult RedirectWithVariant(string action, object routeValues)
    {
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        var values = new Microsoft.AspNetCore.Routing.RouteValueDictionary(routeValues);
        if (variant.Segment.Length > 0)
            values[ContentVariantScopeFilter.SegmentKey] = variant.Segment;
        if (AdminCultureUrls.CultureOverride(HttpContext, _siteContext.Cultures) is { } culture)
            values[ContentVariantScopeFilter.CultureKey] = culture;
        return RedirectToAction(action, values);
    }
}
