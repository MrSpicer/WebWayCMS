using System.Text.Json;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Slugs;
using WebWayCMS.Forms;
using WebWayCMS.Interfaces;
using WebWayCMS.Mapping;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.PageHistory;
using WebWayCMS.Models.Shared;
using WebWayCMS.Pages;
using WebWayCMS.Services;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Page;

/// <inheritdoc cref="IPageReader"/>
public sealed class PageReader : IPageReader
{
    private readonly IContentStore<PageDTO> _store;
    private readonly ICMSRouteService _routeService;
    private readonly IPageHistoryService _pageHistory;
    private readonly IContentVariantScope _variantScope;
    private readonly IContentReadContext? _readContext;

    public PageReader(
        IContentStore<PageDTO> store,
        ICMSRouteService routeService,
        IPageHistoryService pageHistory,
        IContentVariantScope? variantScope = null,
        IContentReadContext? readContext = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _routeService = routeService ?? throw new ArgumentNullException(nameof(routeService));
        _pageHistory = pageHistory ?? throw new ArgumentNullException(nameof(pageHistory));
        _variantScope = variantScope ?? new ContentVariantScope();
        _readContext = readContext;
    }

    public async Task<PageIndexViewModel> GetPageIndexAsync(CancellationToken ct = default)
    {
        var pages = await GetAllDraftsForReadAsync(ct);
        var activeRoutes = PageTreeBuilder.OrderRoutesForRead(_readContext, await _routeService.GetAllRoutesAsync(ct));
        var publishedNodeIds = await _store.GetPublishedNodeIdsAsync(ct) ?? [];

        // A published page whose drafts (its own fields or its zones) differ from what is live has pending
        // changes; drafts equal to it (left by a discard or a revert) do not.
        var pendingPages = await _pageHistory.GetPagesWithUnpublishedChangesAsync(
            pages.Select(p => p.Version.Node.Id), ct) ?? [];
        return new PageIndexViewModel
        {
            Pages = PageTreeBuilder.BuildTree(pages, activeRoutes, publishedNodeIds, pendingPages, string.Empty, []),
        };
    }

    /// <summary>
    /// The pages a read chain sees: the best current draft of each page in the chain's variants (the requested
    /// culture's translated title wins; an untranslated page falls back to the default language's).
    /// </summary>
    private async Task<List<PageDTO>> GetAllDraftsForReadAsync(CancellationToken ct)
    {
        if (_readContext == null || _readContext.Variants.IsSingleEntry)
            return await _store.GetAllCurrentDraftsAsync(ct);

        var byNode = new Dictionary<Guid, PageDTO>();
        foreach (var variant in _readContext.Variants.Entries)
        {
            using (_variantScope.Use(variant))
            {
                foreach (var page in await _store.GetAllCurrentDraftsAsync(ct))
                    byNode.TryAdd(page.Version.Node.Id, page);
            }
        }
        return byNode.Values.OrderByDescending(p => p.Version.CreatedUtc).ToList();
    }
}
