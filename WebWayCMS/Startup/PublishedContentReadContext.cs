using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Startup;

/// <summary>
/// The rendering-only read context. Hard-codes <see cref="ContentReadMode.Published"/> so a
/// rendering-only host is physically incapable of serving a draft. The variant chain is resolved once
/// per request (the free resolver returns the default only until a culture/segment resolver replaces it).
/// </summary>
internal sealed class PublishedContentReadContext : IContentReadContext
{
    private readonly ContentVariantChain _variants;

    public PublishedContentReadContext(IContentVariantResolver? resolver = null)
        => _variants = (resolver ?? new DefaultContentVariantResolver()).Resolve();

    public ContentReadMode Mode => ContentReadMode.Published;

    public string Culture => _variants.Entries[0].Culture;

    public string Segment => _variants.Entries[0].Segment;

    public ContentVariantChain Variants => _variants;
}
