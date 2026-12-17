using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.PageHistory;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.PageLayout;

/// <summary>
/// The <c>pagelayouts</c> content type: an MVC layout file (<see cref="PageLayoutDTO.ViewName"/>) plus the zones its
/// layout zones render. A layout is edited in the zone editor like a page: its zone items are drafts until the layout
/// is published (<see cref="PublishLayoutAsync"/> cascades to them), and every change is a page-history entry. Its
/// zones' routable widgets register no widget routes (a layout has no URL). Admin only (no <c>WriteRoles</c>).
/// </summary>
public sealed class PageLayoutModel : AdminCrudModel<PageLayoutDTO>, IPageLayoutModel
{
    public const string ContentTypeKey = "pagelayouts";

    /// <summary>The delete refusal for a layout a site uses as its default.</summary>
    public const string SiteDefaultDeleteMessage =
        "This page layout is the site's default page layout, so it can't be deleted.";

    private readonly IContentStore<PageLayoutDTO> _store;
    private readonly IMapper _mapper;
    private readonly IContentZoneService _zones;
    private readonly IPageHistoryService _pageHistory;
    private readonly ISiteService _sites;
    private readonly ISiteContext _siteContext;

    protected override IContentStore<PageLayoutDTO> Store => _store;

    public override string ContentType => ContentTypeKey;
    public override string DisplayName => "Page Layout";
    public override bool SupportsPreview => true;
    public override string IndexViewPath => "~/Views/AdminPageLayout/PageLayouts.cshtml";
    public override string UpsertViewPath => "~/Views/AdminPageLayout/PageLayoutUpsert.cshtml";

    public PageLayoutModel(
        IContentStore<PageLayoutDTO> store,
        IMapper mapper,
        IContentZoneService zones,
        IPageHistoryService pageHistory,
        ISiteService sites,
        ISiteContext siteContext,
        AdminCrudServices services)
        : base(services)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
        _zones = zones ?? throw new ArgumentNullException(nameof(zones));
        _pageHistory = pageHistory ?? throw new ArgumentNullException(nameof(pageHistory));
        _sites = sites ?? throw new ArgumentNullException(nameof(sites));
        _siteContext = siteContext ?? throw new ArgumentNullException(nameof(siteContext));
    }

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(QueryCollection.Empty, ct);

    /// <summary>One page of the layouts (newest first), by title within the page.</summary>
    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        // The chain read, so a layout not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain read (and its SQL).
        var page = await _store.GetCurrentDraftsInChainPageAsync(skip, take, ct);
        var layouts = page.Items;
        var published = await _store.GetPublishedNodeIdsAsync(ct) ?? [];
        var pending = await _pageHistory.GetPagesWithUnpublishedChangesAsync(layouts.Select(l => l.Version.Node.Id), ct) ?? [];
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
                    CreationDate = l.Version.Node.CreatedUtc,
                    ModificationDate = l.Version.CreatedUtc,
                    SourceCulture = l.Version.Culture,
                    SourceSegment = l.Version.Segment
                })
                .ToList()
        };
    }

    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await LoadUpsertAsync(id, _mapper.Map<PageLayoutUpsertViewModel>, ct);

    public override object CreateEmptyUpsertViewModel() => new PageLayoutUpsertViewModel();

    public override Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => MapRestoreAsync(historicalId, _mapper.Map<PageLayoutUpsertViewModel>, ct);

    protected override async Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (PageLayoutUpsertViewModel)model;
        var note = vm.NodeId is { } id && id != Guid.Empty ? "Layout edited" : "Layout created";

        AdminSaveResult result;
        using (ChangeSetScope.UseChangeNote(note))
            result = await SaveDraftAsync(_mapper.Map<PageLayoutDTO>(vm), vm, "An error occurred while saving the page layout.", ct);
        if (result.Success)
            await _pageHistory.RecordDraftAsync(vm.NodeId!.Value, note, ct);
        return result;
    }

    /// <summary>A restored layout version is a change to the layout's set, so it is recorded in page history.</summary>
    protected override async Task<AdminSaveResult> RestoreVersionCoreAsync(Guid versionId, CancellationToken ct = default)
    {
        using var _ = ChangeSetScope.Begin(ChangeSetKind.Restore, null, null);
        var result = await _store.RestoreAsync(versionId, ct);
        if (!result.Success)
            return new AdminSaveResult(false, result.ErrorMessage);

        var restored = await _store.GetVersionAsync(result.VersionId, ct);
        await _pageHistory.RecordDraftAsync(result.NodeId, $"Layout: {restored?.Version.ChangeNote ?? "Restored an earlier version"}", ct);
        return new AdminSaveResult(true);
    }

    protected override async Task<AdminSaveResult> PublishCoreAsync(Guid nodeId, CancellationToken ct = default)
    {
        var (success, error) = await PublishLayoutAsync(nodeId, ct);
        return new AdminSaveResult(success, error);
    }

    /// <summary>
    /// Takes the layout off the live site; a translation also takes its own zone items offline (the default layout it
    /// falls back to would otherwise show them).
    /// </summary>
    protected override async Task<AdminSaveResult> UnpublishCoreAsync(Guid nodeId, CancellationToken ct = default)
    {
        var result = await _store.UnpublishAsync(nodeId, ct);
        if (result.Success)
            await _zones.UnpublishRootZoneVariantAsync(nodeId, ct);
        return AdminSaveResult.FromWrite(result);
    }

    /// <summary>A deleted translation leaves none of its zone items live.</summary>
    protected override async Task OnVariantDeletedAsync(Guid nodeId, ContentVariant variant, CancellationToken ct)
    {
        using (VariantScope.Use(variant))
            await _zones.UnpublishRootZoneVariantAsync(nodeId, ct);
    }

    public Task<(bool Success, string? ErrorMessage)> PublishLayoutAsync(Guid nodeId, CancellationToken ct = default)
        => Lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Publish, ContentType, nodeId),
            c => PublishLayoutCoreAsync(nodeId, c),
            reason => (false, (string?)reason), ct);

    private async Task<(bool Success, string? ErrorMessage)> PublishLayoutCoreAsync(Guid nodeId, CancellationToken ct)
    {
        using var _ = ChangeSetScope.Begin(ChangeSetKind.Publish, nodeId, null);

        var result = await _store.PublishAsync(nodeId, ct);
        if (!result.Success)
            return (false, result.ErrorMessage);

        var zones = await _zones.PublishPageZonesAsync(nodeId, ct);
        await _pageHistory.CaptureAsync(nodeId, ct);
        return zones.Errors.Count == 0
            ? (true, null)
            : (false, "Layout published; some zone changes failed: " + string.Join(" ", zones.Errors));
    }

    public Task<PageZonePublishResult> PublishZoneItemsAsync(Guid layoutNodeId, IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct = default)
        => Lifecycle.RunAsync(
            new ContentOperation(ContentLifecycleAction.Publish, ContentType, layoutNodeId),
            c => PublishZoneItemsCoreAsync(layoutNodeId, itemNodeIds, c),
            reason => new PageZonePublishResult([], [reason]), ct);

    private async Task<PageZonePublishResult> PublishZoneItemsCoreAsync(Guid layoutNodeId, IReadOnlyCollection<Guid> itemNodeIds, CancellationToken ct)
    {
        using var _ = ChangeSetScope.Begin(ChangeSetKind.Publish, layoutNodeId, null);

        var zones = await _zones.PublishPageZoneItemsAsync(layoutNodeId, itemNodeIds, ct);
        await _pageHistory.CaptureAsync(layoutNodeId, ct);
        return zones;
    }

    /// <summary>A layout version a page-history entry captured cannot be deleted while that entry exists.</summary>
    protected override async Task<(bool Success, string? ErrorMessage)> TryDeleteVersionCoreAsync(Guid id, CancellationToken ct = default)
    {
        var entries = await _pageHistory.GetSnapshotsReferencingVersionAsync(id, ct);
        if (entries.Count > 0)
            return (false, PageHistoryMessages.VersionInHistory(entries[0]));

        return await DeleteVersionCoreAsync(id, ct)
            ? (true, null)
            : (false, IAdminCrudHandler.VersionNotDeletedMessage);
    }

    /// <summary>
    /// Refuses a layout a site uses as its default; otherwise deletes through the relation engine (a page that picks
    /// the layout blocks the delete, its zones go with it).
    /// </summary>
    protected override async Task<(bool Success, string? ErrorMessage, int DeletedDescendants)> TryDeleteCoreAsync(Guid id, CancellationToken ct = default)
    {
        if ((await _sites.GetSitesUsingDefaultPageLayoutAsync(id, ct)).Count > 0)
            return (false, SiteDefaultDeleteMessage, 0);

        return await base.TryDeleteCoreAsync(id, ct);
    }

    /// <summary>Deletes this layout and its zones (with their items).</summary>
    protected override async Task<bool> DeleteSelfAsync(Guid id, CancellationToken ct = default)
    {
        await _zones.DeletePageZonesAsync(id, ct);
        return await base.DeleteSelfAsync(id, ct);
    }

    private async Task<Guid?> SiteDefaultAsync(CancellationToken ct)
        => _siteContext.SiteId is { } siteId ? (await _sites.GetAsync(siteId, ct))?.DefaultPageLayoutNodeId : null;
}
