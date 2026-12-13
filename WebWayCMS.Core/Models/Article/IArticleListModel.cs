using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.Article;

public interface IArticleListModel
{
    /// <summary>The first page of the admin list.</summary>
    Task<ArticleListIndexViewModel> GetArticleListIndexAsync(CancellationToken ct = default);

    /// <summary>One page of the admin list, newest first.</summary>
    Task<ArticleListIndexViewModel> GetArticleListIndexAsync(int skip, int take, CancellationToken ct = default);
    Task<ArticleListUpsertViewModel?> GetArticleListUpsertAsync(Guid? nodeId, CancellationToken ct = default);
    Task<(bool Success, string? ErrorMessage)> SaveArticleListUpsertAsync(ArticleListUpsertViewModel model, CancellationToken ct = default);
    Task<bool> DeleteArticleListAsync(Guid nodeId, CancellationToken ct = default);
    Task<VersionHistoryViewModel?> GetVersionHistoryAsync(Guid nodeId, CancellationToken ct = default);
    Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default);
}
