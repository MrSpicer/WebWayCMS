using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.ContentBlock;

public interface IContentBlockModel
{
    Task<ContentBlockViewModel?> GetViewModelByNodeIdAsync(Guid nodeId, CancellationToken ct = default);
    /// <summary>The first page of the admin list.</summary>
    Task<ContentBlockIndexViewModel> GetContentBlockIndexAsync(CancellationToken ct = default);

    /// <summary>One page of the admin list, newest first.</summary>
    Task<ContentBlockIndexViewModel> GetContentBlockIndexAsync(int skip, int take, CancellationToken ct = default);
    Task<ContentBlockUpsertViewModel?> GetUpsertModelAsync(Guid? nodeId, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid nodeId, CancellationToken ct = default);
    Task<VersionHistoryViewModel?> GetVersionHistoryAsync(Guid nodeId, CancellationToken ct = default);
    Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default);
}
