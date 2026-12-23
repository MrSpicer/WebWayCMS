using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Themes;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.PageLayout;

/// <summary>The page layout admin screens. Writes go through <see cref="PageLayoutModel"/>.</summary>
public sealed class PageLayoutAdminHandler : AdminCrudModel<PageLayoutDTO>
{
    private readonly IPageSetService _pageSets;
    private readonly ISiteService _sites;
    private readonly ISiteContext _siteContext;
    private readonly IThemeViewDiscovery? _themeViews;

    public PageLayoutAdminHandler(PageLayoutModel writes, IContentStore<PageLayoutDTO> store, IPageSetService pageSets, ISiteService sites, ISiteContext siteContext, IContentVariantScope? variantScope = null, IThemeViewDiscovery? themeViews = null)
        : base(writes, store, variantScope)
    {
        _pageSets = pageSets ?? throw new ArgumentNullException(nameof(pageSets));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
        _themeViews = themeViews;
    }

    public override bool SupportsPreview => true;

    public override string IndexViewPath => "~/Views/AdminPageLayout/PageLayouts.cshtml";

    public override string UpsertViewPath => "~/Views/AdminPageLayout/PageLayoutUpsert.cshtml";

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(QueryCollection.Empty, ct);

    /// <summary>One page of the layouts (newest first), by title within the page.</summary>
    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        // The chain read, so a layout not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain read (and its SQL).
        var page = await Store.GetCurrentDraftsInChainPageAsync(skip, take, ct);
        var layouts = page.Items;
        var published = await Store.GetPublishedNodeIdsAsync(ct) ?? [];
        var pending = await _pageSets.GetPagesWithUnpublishedChangesAsync(layouts.Select(l => l.Version.Node.Id), ct) ?? [];
        var siteDefault = await SiteDefaultAsync(ct);

        return new PageLayoutIndexViewModel
        {
            Paging = ListPaging.Of(page),
            PageLayouts = layouts
                .OrderBy(l => l.Version.Title, StringComparer.OrdinalIgnoreCase)
                .Select(l => new PageLayoutItemViewModel
                {
                    NodeId = l.Version.Node.Id,
                    Title = l.Version.Title ?? string.Empty,
                    ViewName = l.ViewName,
                    IsPublished = published.Contains(l.Version.Node.Id),
                    HasPendingChanges = published.Contains(l.Version.Node.Id) && pending.Contains(l.Version.Node.Id),
                    IsSiteDefault = siteDefault == l.Version.Node.Id,
                    MissingInPublicTheme = _themeViews?.IsLayoutMissingFromPublicTheme(l.ViewName ?? string.Empty) == true,
                    CreationDate = l.Version.Node.CreatedUtc,
                    ModificationDate = l.Version.CreatedUtc,
                    SourceCulture = l.Version.Culture,
                    SourceSegment = l.Version.Segment
                })
                .ToList()
        };
    }

    private async Task<Guid?> SiteDefaultAsync(CancellationToken ct)
        => _siteContext.SiteId is { } siteId ? (await _sites.GetAsync(siteId, ct))?.DefaultPageLayoutNodeId : null;
}
