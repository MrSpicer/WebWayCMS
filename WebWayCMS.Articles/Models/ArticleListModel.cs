using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Article;

/// <summary>
/// Article lists: a named grouping that articles belong to (the <see cref="ArticleModel.ListRelation"/>
/// containment). The list is the admin entry point for articles — each row links to the Articles page
/// filtered to it. Deleting a list deletes its articles in the same transaction (the relation engine's
/// containment cascade).
/// </summary>
public sealed class ArticleListModel : ContentWriteHandler<ArticleListDTO>
{
    private readonly IContentStore<ArticleListDTO> _listStore;

    private readonly IMapper _mapper;

    protected override IContentStore<ArticleListDTO> Store => _listStore;

    public override string ContentType => "articlelists";

    public override string DisplayName => "Article List";

    public ArticleListModel(
        IContentStore<ArticleListDTO> listStore,
        IMapper mapper,
        ContentWriteServices services)
        : base(services)
    {
        _listStore = listStore ?? throw new ArgumentNullException(nameof(listStore));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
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

    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await GetArticleListUpsertAsync(id, ct);

    public override object CreateEmptyUpsertViewModel() => new ArticleListUpsertViewModel();

    protected override Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
        => SaveListDraftAsync((ArticleListUpsertViewModel)model, ct);
}
