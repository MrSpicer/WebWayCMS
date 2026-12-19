using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Data.Slugs;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Article;

/// <summary>The article admin screens: the Articles page filters by list with <c>?list={nodeId}</c>. Writes go through <see cref="ArticleModel"/>.</summary>
public sealed class ArticleAdminHandler : AdminCrudModel<ArticleDTO>
{
    private readonly IContentStore<ArticleListDTO> _listStore;
    private readonly IMapper _mapper;

    public ArticleAdminHandler(ArticleModel writes, IContentStore<ArticleDTO> store, IContentStore<ArticleListDTO> listStore, IMapper mapper, IContentVariantScope? variantScope = null)
        : base(writes, store, variantScope)
    {
        _listStore = listStore ?? throw new ArgumentNullException(nameof(listStore));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    /// <summary>The query-string key the admin index reads its list filter from (a new article preselects its list with <c>?ArticleListId=</c>).</summary>
    public const string ListQueryKey = "list";

    public override string[]? WriteRoles => UserProfileRules.AdminOrEditor;

    public override string IndexViewPath => "~/Views/AdminArticle/Articles.cshtml";

    public override string UpsertViewPath => "~/Views/AdminArticle/Upsert.cshtml";

    // ─── admin ────────────────────────────────────────────────────────────────

    public override Task<object> GetIndexViewModelAsync(CancellationToken ct = default)
        => GetIndexViewModelAsync(listFilter: null, 0, ContentPaging.DefaultTake, ct);

    public override Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
    {
        var (skip, take) = ListPaging.FromQuery(query);
        return GetIndexViewModelAsync(ParseListFilter(query), skip, take, ct);
    }

    private async Task<object> GetIndexViewModelAsync(Guid? listFilter, int skip, int take, CancellationToken ct)
    {
        // The chain read, so an untranslated list's title still resolves (the filter's heading and dropdown
        // name it), and the dropdown offers every list visible in the selected culture.
        var lists = await _listStore.GetAllCurrentDraftsInChainAsync(ct);
        var listTitles = lists.ToDictionary(l => l.Version.Node.Id, l => l.Version.Title ?? string.Empty);

        // The chain reads, so an article not translated into the selected variant shows its fallback, marked by the
        // variant the shown draft belongs to; the default variant keeps the plain reads (and their SQL).
        var articles = listFilter.HasValue
            ? await Store.FindCurrentDraftsRelatedInChainPageAsync(ArticleModel.ListRelation, listFilter.Value, skip, take, ct)
            : await Store.GetCurrentDraftsInChainPageAsync(skip, take, ct);

        var items = articles.Items.Select(a =>
        {
            var item = _mapper.Map<ArticleItemViewModel>(a);
            item.ArticleListTitle = listTitles.GetValueOrDefault(item.ArticleListId, string.Empty);
            item.SourceCulture = a.Version.Culture;
            item.SourceSegment = a.Version.Segment;
            return item;
        }).ToList();

        return new ArticleIndexViewModel
        {
            Articles = items,
            Paging = ListPaging.Of(articles),
            ArticleLists = lists.Select(l => _mapper.Map<ArticleListItemViewModel>(l)).ToList(),
            SelectedListId = listFilter,
            SelectedListTitle = listFilter.HasValue ? listTitles.GetValueOrDefault(listFilter.Value) : null
        };
    }

    private static Guid? ParseListFilter(IQueryCollection query)
        => Guid.TryParse(query[ListQueryKey].FirstOrDefault(), out var id) && id != Guid.Empty
            ? id
            : null;
}
