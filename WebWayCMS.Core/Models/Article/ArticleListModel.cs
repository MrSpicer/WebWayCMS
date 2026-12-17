using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Article;

/// <summary>
/// Article lists: a named grouping that articles belong to (the <see cref="ArticleModel.ListRelation"/>
/// containment). The list is the admin entry point for articles — each row links to the Articles page
/// filtered to it. Deleting a list deletes its articles in the same transaction (the relation engine's
/// containment cascade).
/// </summary>
public sealed class ArticleListModel : AdminCrudModel<ArticleListDTO>, IArticleListModel
{
    private readonly IContentStore<ArticleDTO> _articleStore;
    private readonly IContentStore<ArticleListDTO> _listStore;
    private readonly IMapper _mapper;

    protected override IContentStore<ArticleListDTO> Store => _listStore;

    public override string ContentType => "articlelists";
    public override string DisplayName => "Article List";
    public override string IndexViewPath => "~/Views/AdminArticle/Index.cshtml";
    public override string UpsertViewPath => "~/Views/AdminArticle/ArticleListUpsert.cshtml";

    public ArticleListModel(
        IContentStore<ArticleListDTO> listStore,
        IContentStore<ArticleDTO> articleStore,
        IMapper mapper,
        AdminCrudServices services)
        : base(services)
    {
        _listStore = listStore ?? throw new ArgumentNullException(nameof(listStore));
        _articleStore = articleStore ?? throw new ArgumentNullException(nameof(articleStore));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    public Task<ArticleListIndexViewModel> GetArticleListIndexAsync(CancellationToken ct = default)
        => GetArticleListIndexAsync(0, ContentPaging.DefaultTake, ct);

    public async Task<ArticleListIndexViewModel> GetArticleListIndexAsync(int skip, int take, CancellationToken ct = default)
    {
        // The chain read, so a list not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain read (and its SQL).
        var page = await _listStore.GetCurrentDraftsInChainPageAsync(skip, take, ct);
        // The chain count, so a list's number matches what its (chain-read) articles page shows — a list can
        // otherwise read 0 articles while its page lists the untranslated ones through their fallback.
        var counts = await _articleStore.CountCurrentDraftsByRelationInChainAsync(ArticleModel.ListRelation, ct);

        return new ArticleListIndexViewModel
        {
            Paging = ListPaging.Of(page),
            ArticleLists = page.Items.Select(l =>
            {
                var item = _mapper.Map<ArticleListItemViewModel>(l);
                item.ArticleCount = counts.GetValueOrDefault(l.Version.Node.Id);
                item.SourceCulture = l.Version.Culture;
                item.SourceSegment = l.Version.Segment;
                return item;
            }).ToList()
        };
    }

    public Task<ArticleListUpsertViewModel?> GetArticleListUpsertAsync(Guid? nodeId, CancellationToken ct = default)
        => LoadUpsertAsync(nodeId, _mapper.Map<ArticleListUpsertViewModel>, ct);

    public async Task<(bool Success, string? ErrorMessage)> SaveArticleListUpsertAsync(ArticleListUpsertViewModel model, CancellationToken ct = default)
    {
        if (model == null) throw new ArgumentNullException(nameof(model));

        var result = await SaveListDraftAsync(model, ct);
        return (result.Success, result.ErrorMessage);
    }

    private Task<AdminSaveResult> SaveListDraftAsync(ArticleListUpsertViewModel model, CancellationToken ct)
        => SaveDraftAsync(_mapper.Map<ArticleListDTO>(model), model, "Unable to update article list. It may have been removed.", ct);

    /// <summary>
    /// Deletes the list and every article in it, as one transaction (the relation engine's containment
    /// cascade); any failure rolls the whole delete back.
    /// </summary>
    public Task<bool> DeleteArticleListAsync(Guid nodeId, CancellationToken ct = default)
        => DeleteAsync(nodeId, ct);

    public Task<VersionHistoryViewModel?> GetVersionHistoryAsync(Guid nodeId, CancellationToken ct = default)
        => BuildVersionHistoryAsync(nodeId, ct: ct);

    public override Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => MapRestoreAsync(historicalId, _mapper.Map<ArticleListUpsertViewModel>, ct);

    // IAdminCrudHandler members
    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => await GetArticleListIndexAsync(ct);

    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        return await GetArticleListIndexAsync(skip, take, ct);
    }

    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await GetArticleListUpsertAsync(id, ct);

    public override object CreateEmptyUpsertViewModel() => new ArticleListUpsertViewModel();

    protected override Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
        => SaveListDraftAsync((ArticleListUpsertViewModel)model, ct);

    // The list alone is deleted by the base DeleteSelfAsync; its articles go first in the containment cascade.
}
