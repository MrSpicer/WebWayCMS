namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// One variant axis position: a culture (BCP 47 tag, lowercase, <see cref="string.Empty"/> for the site's default
/// culture) and a segment (<see cref="string.Empty"/> for the default segment; a module stores the segment item's
/// node id there). Both columns already exist on <see cref="Models.ContentVersion"/>, so the default variant needs no
/// data migration.
/// </summary>
/// <remarks>
/// The culture and segment of a <c>default(ContentVariant)</c> (a record struct's zero value, also what an omitted
/// optional argument leaves) are <see langword="null"/>; the properties below normalize them to <see cref="string.Empty"/>,
/// and equality/hashing compare the normalized values, so <c>default</c> is the default variant.
/// </remarks>
public readonly record struct ContentVariant
{
    private readonly string? _culture;
    private readonly string? _segment;

    public ContentVariant(string? culture, string? segment)
    {
        _culture = culture;
        _segment = segment;
    }

    /// <summary>
    /// The expected version number of a form that starts a variant (a translation with no version yet): the save
    /// starts it, and is refused as stale only if the variant got a draft of its own meanwhile.
    /// </summary>
    public const int NotStartedVersionNumber = -1;

    /// <summary>The default variant: the site's default culture and the default segment.</summary>
    public static ContentVariant Default => new(string.Empty, string.Empty);

    /// <summary>The culture (BCP 47 tag); empty for the site's default culture.</summary>
    public string Culture => _culture ?? string.Empty;

    /// <summary>The segment; empty for the default segment.</summary>
    public string Segment => _segment ?? string.Empty;

    /// <summary>A stable key for cache keys and output-cache variation.</summary>
    public string Key => $"{Culture}:{Segment}";

    public bool Equals(ContentVariant other)
        => string.Equals(Culture, other.Culture, StringComparison.Ordinal)
        && string.Equals(Segment, other.Segment, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Culture, Segment);
}
