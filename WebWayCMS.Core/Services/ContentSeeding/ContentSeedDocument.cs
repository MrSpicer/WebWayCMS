using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// A content seed document: a list of content items (top-level items and zone items) to create or update, and
/// optionally the site or sites they belong to.
/// </summary>
public sealed class ContentSeedDocument
{
    /// <summary>
    /// The site the document's items belong to, declared or (with an id alone) named (see <see cref="ContentSeedSite"/>);
    /// null: the default site.
    /// </summary>
    public ContentSeedSite? Site { get; set; }

    /// <summary>A tenant this document declares (created once; its connection string reference is resolved from configuration).</summary>
    public ContentSeedTenant? Tenant { get; set; }

    /// <summary>
    /// <c>"language"</c> makes the document's translated items apply by language: an item naming <c>fr</c> applies to
    /// <c>fr</c> when the site enables it, and to each enabled regional French culture that cannot already fall back
    /// to it; when no French is enabled the items are skipped quietly. Absent (or any other value) keeps the exact
    /// culture match and its warning.
    /// </summary>
    public string? CultureMatch { get; set; }

    /// <summary>
    /// Applies the document's items to every site, each getting its own copy (its own nodes and ledger rows): the pages a
    /// module ships. A <see cref="Site"/> block beside it still declares that site.
    /// </summary>
    public bool EverySite { get; set; }

    public List<ContentSeedItem>? Items { get; set; } = new();

    /// <summary>
    /// The document's other top-level properties, each applied by the <see cref="IContentSeedBlockHandler"/> of that name
    /// (a property starting with <c>$</c>, such as <c>$schema</c>, is ignored).
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Blocks { get; set; }
}
