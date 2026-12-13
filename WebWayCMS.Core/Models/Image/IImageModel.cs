using WebWayCMS.Models.Shared;

namespace WebWayCMS.Models.Image;

public interface IImageModel
{
    Task<ImageViewModel?> GetViewModelByNodeIdAsync(Guid nodeId, CancellationToken ct = default);
    /// <summary>The first page of the admin list.</summary>
    Task<ImageIndexViewModel> GetImageIndexAsync(CancellationToken ct = default);

    /// <summary>One page of the admin list, newest first.</summary>
    Task<ImageIndexViewModel> GetImageIndexAsync(int skip, int take, CancellationToken ct = default);
    Task<ImageUpsertViewModel?> GetUpsertModelAsync(Guid? nodeId, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid nodeId, CancellationToken ct = default);
    Task<VersionHistoryViewModel?> GetVersionHistoryAsync(Guid nodeId, CancellationToken ct = default);
    Task<bool> DeleteVersionAsync(Guid id, CancellationToken ct = default);
}
