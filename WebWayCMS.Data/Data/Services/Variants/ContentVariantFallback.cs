using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The variants a write variant falls back to, in the order its visitors read them: the variant's culture without its
/// segment, the culture's enabled parents (<c>fr-ca</c> → <c>fr</c>), then the default variant. What the admin shows
/// for an item the write variant does not have yet, and what that item's first save in the variant copies.
/// </summary>
public static class ContentVariantFallback
{
    /// <summary>
    /// <paramref name="write"/> followed by its fallbacks (ending with <see cref="ContentVariant.Default"/>), given the
    /// site's enabled <paramref name="cultures"/>; the default-only chain for the default variant.
    /// </summary>
    public static ContentVariantChain ChainFor(ContentVariant write, IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);
        if (write == ContentVariant.Default)
            return ContentVariantChain.Default;

        var entries = new List<ContentVariant> { write };
        if (write.Culture.Length > 0)
        {
            if (write.Segment.Length > 0)
                entries.Add(new ContentVariant(write.Culture, string.Empty));
            entries.AddRange(CultureVariantResolver.CultureEntries(write.Culture, cultures));
        }

        return new ContentVariantChain(entries);
    }

    /// <summary>The fallbacks of <paramref name="write"/> alone (its chain without itself), best first.</summary>
    public static IReadOnlyList<ContentVariant> After(ContentVariant write, IReadOnlyList<SiteCultureInfo> cultures)
        => ChainFor(write, cultures).Entries.Where(e => e != write).ToList();
}
