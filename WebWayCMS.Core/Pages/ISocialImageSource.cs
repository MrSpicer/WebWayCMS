namespace WebWayCMS.Pages;

/// <summary>
/// Finds the image a page's <see cref="Controllers.PageConfiguration.SocialImageNodeId"/> names, at the request's read
/// context. The Media module implements it; without one a page has no social image.
/// </summary>
public interface ISocialImageSource
{
    /// <summary>The image, or null when it is not visible or has no file.</summary>
    Task<SocialImage?> GetAsync(Guid nodeId, CancellationToken ct = default);
}
