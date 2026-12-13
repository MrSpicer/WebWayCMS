using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests;

/// <summary>A read context over an explicit, possibly multi-entry, variant chain.</summary>
internal sealed class VariantReadContext : IContentReadContext
{
    public VariantReadContext(ContentReadMode mode, params ContentVariant[] variants)
        => (Mode, Variants) = (mode, new ContentVariantChain(variants));

    public ContentReadMode Mode { get; }
    public ContentVariantChain Variants { get; }
    public string Culture => Variants.Entries[0].Culture;
    public string Segment => Variants.Entries[0].Segment;
}
