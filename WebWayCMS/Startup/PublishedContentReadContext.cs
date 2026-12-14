using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Startup;

/// <summary>
/// The rendering-only read context. Hard-codes <see cref="ContentReadMode.Published"/> so a
/// rendering-only host is physically incapable of serving a draft. The variant chain is resolved lazily, the first
/// time a read asks for it: the route transformer runs first and marks the request's culture, which the culture
/// resolver reads.
/// </summary>
internal sealed class PublishedContentReadContext : IContentReadContext
{
    private readonly IContentVariantResolver _resolver;
    private ContentVariantChain? _variants;

    public PublishedContentReadContext(IContentVariantResolver? resolver = null)
        => _resolver = resolver ?? new DefaultContentVariantResolver();

    public ContentReadMode Mode => ContentReadMode.Published;

    public string Culture => Variants.Entries[0].Culture;

    public string Segment => Variants.Entries[0].Segment;

    public ContentVariantChain Variants => _variants ??= _resolver.Resolve();
}
