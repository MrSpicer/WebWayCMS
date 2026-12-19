namespace WebWayCMS.Models.ContentBlock;

/// <summary>Public (read-context aware) content block reads, used by the Content Block widget.</summary>
public interface IContentBlockReader
{
    /// <summary>The content block with this node id, or null when it is not visible.</summary>
    Task<ContentBlockViewModel?> GetViewModelByNodeIdAsync(Guid nodeId, CancellationToken ct = default);
}
