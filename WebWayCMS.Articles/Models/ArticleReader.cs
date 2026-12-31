using Microsoft.AspNetCore.Http;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Slugs;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Article;

/// <inheritdoc cref="IArticleReader"/>
public sealed class ArticleReader : IArticleReader
{
    private readonly IContentStore<ArticleDTO> _store;
    private readonly IContentStore<ArticleListDTO> _listStore;
    private readonly IMapper _mapper;

    public ArticleReader(
        IContentStore<ArticleDTO> store,
        IContentStore<ArticleListDTO> listStore,
        IMapper mapper)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _listStore = listStore ?? throw new ArgumentNullException(nameof(listStore));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    // ─── public reads (widget) ────────────────────────────────────────────────

    // The store hides an article whose list is not visible in the read context (containment).

    public async Task<ArticleViewModel?> GetViewModelAsync(Guid nodeId, CancellationToken ct = default)
        => Map(await _store.GetAsync(nodeId, ct));

    public async Task<ArticleViewModel?> GetBySlugAsync(string slug, CancellationToken ct = default)
        => Map(await _store.GetBySlugAsync(slug, ct));

    public async Task<IReadOnlyDictionary<string, string>> GetPublishedSlugsAsync(Guid nodeId, CancellationToken ct = default)
        => (await _store.GetAllVersionsAsync(nodeId, ct))
            .Where(v => v.Version.State == ContentVersionState.Published
                     && v.Version.Segment.Length == 0
                     && !string.IsNullOrEmpty(v.Version.Slug))
            .GroupBy(v => v.Version.Culture, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Version.Slug!, StringComparer.Ordinal);

    public async Task<ArticleListViewModel?> GetListAsync(Guid articleListNodeId, int? maxItems, string? sortOrder, CancellationToken ct = default)
    {
        var list = await _listStore.GetAsync(articleListNodeId, ct);
        if (list == null) return null;

        var articles = await _store.FindRelatedAsync(ArticleModel.ListRelation, articleListNodeId, ct);
        var sorted = ArticleSortOrder.Apply(articles.WithoutHidden().Select(a => _mapper.Map<ArticleViewModel>(a)), sortOrder);

        return new ArticleListViewModel
        {
            ArticleListId = articleListNodeId,
            ArticleListTitle = list.Version.Title ?? string.Empty,
            ArticleListSlug = list.Version.Slug ?? string.Empty,
            Articles = (maxItems is > 0 ? sorted.Take(maxItems.Value) : sorted).ToList()
        };
    }

    private ArticleViewModel? Map(ArticleDTO? dto)
        => dto == null ? null : _mapper.Map<ArticleViewModel>(dto);
}
