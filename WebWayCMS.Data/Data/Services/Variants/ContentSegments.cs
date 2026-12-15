namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Segment-value rules shared by the admin variant filter, MCP, the content seeder and the store: a segment is
/// trimmed and must fit the 64-character <c>ContentVersions.Segment</c> column. Its meaning stays opaque to core;
/// whether a non-empty value names a real segment is checked against the registered segment axis.
/// </summary>
public static class ContentSegments
{
    /// <summary>The longest segment value the database stores (matching the column and ledger).</summary>
    public const int MaxLength = 64;

    /// <summary>The variant axis name that declares the module's segment choices.</summary>
    public const string AxisName = "segment";

    /// <summary>The store refusal for a segment longer than <see cref="MaxLength"/>.</summary>
    public const string TooLongMessage = "The segment is too long (maximum 64 characters).";

    /// <summary>Trims <paramref name="segment"/>; blank becomes the default segment (<c>""</c>), over-long is null.</summary>
    public static string? Normalize(string? segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
            return string.Empty;

        var trimmed = segment.Trim();
        return trimmed.Length <= MaxLength ? trimmed : null;
    }
}
