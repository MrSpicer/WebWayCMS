namespace WebWayCMS.Data.Models;

/// <summary>
/// Ledger row mapping a JSON content seed item's stable <see cref="SeedId"/> key to the
/// CMS-generated <see cref="NodeId"/> it produced (or updated), plus the content hash last applied.
/// Not versioned — it is written by <c>JsonContentSeeder</c> and read back on every boot.
/// </summary>
public record ContentSeedRecordDTO
{
    /// <summary>The site the item was applied to; set by the ledger service.</summary>
    public Guid SiteId { get; set; }

    /// <summary>The stable seed key carried in the JSON file's <c>id</c> field.</summary>
    public Guid SeedId { get; set; }

    /// <summary>The variant culture the row records (<see cref="string.Empty"/> for the default culture).</summary>
    public string Culture { get; set; } = string.Empty;

    /// <summary>The variant segment the row records (<see cref="string.Empty"/> for the default segment).</summary>
    public string Segment { get; set; } = string.Empty;

    public string ContentTypeKey { get; set; } = string.Empty;

    /// <summary>The <see cref="ContentNode.Id"/> the seed key maps to.</summary>
    public Guid NodeId { get; set; }

    /// <summary>SHA-256 hash of the last applied item, used to skip unchanged items on reboot.</summary>
    public string ContentHash { get; set; } = string.Empty;

    /// <summary>Name of the source (embedded resource or file path) the item came from.</summary>
    public string Source { get; set; } = string.Empty;

    public DateTime AppliedUtc { get; set; }

    /// <summary>When the seeded item was redacted: a later seed run skips it so it cannot restore the erased text.</summary>
    public DateTime? RedactedUtc { get; set; }
}
