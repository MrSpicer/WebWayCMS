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

/// <summary>
/// Articles: a top-level content type (draft → publish like every other type). Each article belongs to
/// exactly one article list through the <see cref="ListRelation"/> containment relation, chosen with an
/// ordinary entity picker; the admin Articles page filters by list with <c>?list={nodeId}</c>. Because it
/// is a containment, an article is visible only while its list is, and deleting a list deletes its
/// articles (both done by the relation engine).
/// </summary>
public sealed class ArticleModel : ContentWriteHandler<ArticleDTO>
{
    /// <summary>The article → article list containment relation's name.</summary>
    public const string ListRelation = nameof(ArticleUpsertViewModel.ArticleListId);

    private readonly IContentStore<ArticleDTO> _store;

    private readonly IMapper _mapper;

    protected override IContentStore<ArticleDTO> Store => _store;

    public override string ContentType => "articles";

    public override string DisplayName => "Article";

    public ArticleModel(
        IContentStore<ArticleDTO> store,
        IMapper mapper,
        ContentWriteServices services)
        : base(services)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
    }

    public override async Task<object?> GetUpsertViewModelAsync(Guid? id, IQueryCollection query, CancellationToken ct = default)
        => await LoadUpsertAsync(id, _mapper.Map<ArticleUpsertViewModel>, ct);

    public override object CreateEmptyUpsertViewModel() => new ArticleUpsertViewModel();

    protected override async Task<AdminSaveResult> SaveUpsertCoreAsync(object model, CancellationToken ct = default)
    {
        var vm = (ArticleUpsertViewModel)model;

        // The list itself was checked by the relation binder (SaveUpsertAsync) before this runs.
        var excludeNodeId = vm.NodeId is { } nodeId && nodeId != Guid.Empty ? nodeId : (Guid?)null;
        if (!await IsSlugAvailableAsync(vm.Title, vm.Slug, excludeNodeId, ct))
            return new AdminSaveResult(false, "Another article already uses this slug.", nameof(ArticleUpsertViewModel.Slug));

        return await SaveDraftAsync(_mapper.Map<ArticleDTO>(vm), vm, "Unable to update article. It may have been removed.", ct);
    }

    /// <summary>
    /// Article slugs are global (the widget resolves <c>/{page}/{slug}</c> across every list) and unique per
    /// culture, so a slug another article already answers to in that culture (its translated slug, else its default
    /// one) is rejected. Compared in the stored (normalized) form.
    /// </summary>
    private async Task<bool> IsSlugAvailableAsync(string title, string? slug, Guid? excludeNodeId, CancellationToken ct)
    {
        var effectiveSlug = SlugNormalizer.Normalize(string.IsNullOrWhiteSpace(slug) ? title : slug);
        return !await IsSlugTakenAsync(
            c => _store.FindCurrentDraftsAsync(a => a.Version.Slug == effectiveSlug, c), effectiveSlug, excludeNodeId, ct);
    }

    public override Task<object?> GetRestoreVersionViewModelAsync(Guid historicalId, CancellationToken ct = default)
        => MapRestoreAsync(historicalId, _mapper.Map<ArticleUpsertViewModel>, ct);
}
