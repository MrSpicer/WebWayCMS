using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Forms;

namespace WebWayCMS.Services.Relations;

/// <summary>The <see cref="IRelationTargets"/> over the content types registered with a content store.</summary>
public sealed class InstalledRelationTargets : IRelationTargets
{
    private readonly IContentTypeRegistry _contentTypes;

    public InstalledRelationTargets(IContentTypeRegistry contentTypes)
    {
        _contentTypes = contentTypes ?? throw new ArgumentNullException(nameof(contentTypes));
    }

    public bool IsInstalled(string contentType)
        => _contentTypes.Get(contentType) != null || _contentTypes.Get(contentType + "s") != null;
}
