using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Article;

/// <summary>The article list admin screens. Writes go through <see cref="ArticleListModel"/>.</summary>
public sealed class ArticleListAdminHandler : AdminCrudModel<ArticleListDTO>
{
    private readonly IContentStore<ArticleDTO> _articleStore;
    private readonly IMapper _mapper;

    public ArticleListAdminHandler(ArticleListModel writes, IContentStore<ArticleListDTO> store, IContentStore<ArticleDTO> articleStore, IMapper mapper, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
        _articleStore = articleStore ?? throw new ArgumentNullException(nameof(articleStore));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    public override string IndexViewPath => "~/Views/AdminArticle/Index.cshtml";

    public override string UpsertViewPath => "~/Views/AdminArticle/ArticleListUpsert.cshtml";

    public Task<ArticleListIndexViewModel> GetArticleListIndexAsync(CancellationToken ct = default)
        => GetArticleListIndexAsync(0, ContentPaging.DefaultTake, ct);

    public async Task<ArticleListIndexViewModel> GetArticleListIndexAsync(int skip, int take, CancellationToken ct = default)
    {
        // The chain read, so a list not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain read (and its SQL).
        var page = await Store.GetCurrentDraftsInChainPageAsync(skip, take, ct);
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

    // IAdminCrudHandler members
    public override async Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => await GetArticleListIndexAsync(ct);

    public override async Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        return await GetArticleListIndexAsync(skip, take, ct);
    }
}
