namespace WebWayCMS.Models.Image;

/// <summary>Public (read-context aware) image reads, used by the Image widget and the page head's social image.</summary>
public interface IImageReader
{
    /// <summary>The image with this node id, or null when it is not visible.</summary>
    Task<ImageViewModel?> GetViewModelByNodeIdAsync(Guid nodeId, CancellationToken ct = default);
}
