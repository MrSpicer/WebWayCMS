namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Chooses the ordered <see cref="ContentVariantChain"/> a request reads (and writes) through. Registered with
/// <c>TryAdd</c>, so a paid module's resolver (segments, A/B tests) replaces the free culture-only one.
/// </summary>
public interface IContentVariantResolver
{
    /// <summary>The chain this request reads, best variant first, always ending with the default variant.</summary>
    ContentVariantChain Resolve();

    /// <summary>
    /// False when the response must not be stored in the output cache (per-visitor personalization, e.g. a
    /// visitor-specific experiment assignment).
    /// </summary>
    bool IsCacheable { get; }
}
