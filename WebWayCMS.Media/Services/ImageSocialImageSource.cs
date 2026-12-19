using WebWayCMS.Models.Image;
using WebWayCMS.Pages;

namespace WebWayCMS.Media;

/// <summary>A page's social image from the image library (both host kinds).</summary>
public sealed class ImageSocialImageSource : ISocialImageSource
{
    private readonly IImageReader _images;

    public ImageSocialImageSource(IImageReader images)
    {
        _images = images ?? throw new ArgumentNullException(nameof(images));
    }

    public async Task<SocialImage?> GetAsync(Guid nodeId, CancellationToken ct = default)
    {
        var image = await _images.GetViewModelByNodeIdAsync(nodeId, ct);
        return string.IsNullOrEmpty(image?.Url) ? null : new SocialImage(image.Url, image.AltText);
    }
}
