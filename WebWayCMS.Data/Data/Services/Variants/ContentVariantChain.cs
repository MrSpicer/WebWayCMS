namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The ordered, de-duplicated variants a read falls back through. The first entry is the variant a request asked
/// for; the last is always <see cref="ContentVariant.Default"/>, so a missing translation never causes a 404. A
/// single-entry chain is the common (default-only) case and keeps the plain one-variant query.
/// </summary>
public sealed class ContentVariantChain
{
    /// <summary>The default-only chain, used when nothing selects a culture or segment.</summary>
    public static ContentVariantChain Default { get; } = new([ContentVariant.Default]);

    public ContentVariantChain(IEnumerable<ContentVariant> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var ordered = new List<ContentVariant>();
        foreach (var entry in entries)
        {
            if (entry != ContentVariant.Default && !ordered.Contains(entry))
                ordered.Add(entry);
        }
        ordered.Add(ContentVariant.Default);

        Entries = ordered;
        Key = string.Join(";", ordered.Select(e => e.Key));
    }

    /// <summary>The variants to try, best first, always ending with <see cref="ContentVariant.Default"/>.</summary>
    public IReadOnlyList<ContentVariant> Entries { get; }

    /// <summary>True when only the default variant is read (the fast path: today's plain predicate).</summary>
    public bool IsSingleEntry => Entries.Count == 1;

    /// <summary>A stable key for cache keys; the default-only chain keeps the previous <c>{Culture}:{Segment}</c> shape.</summary>
    public string Key { get; }
}
