namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The free resolver: reads the default variant only. A site that enables no culture and runs no experiment
/// behaves exactly as it did before variants existed. The culture-aware resolver (Phase 4) replaces it.
/// </summary>
public sealed class DefaultContentVariantResolver : IContentVariantResolver
{
    public ContentVariantChain Resolve() => ContentVariantChain.Default;

    public bool IsCacheable => true;
}
