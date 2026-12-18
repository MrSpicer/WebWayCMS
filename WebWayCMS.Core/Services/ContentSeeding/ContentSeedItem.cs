using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// A single content item carried in a seed document: a top-level content item, or — when
/// <see cref="Zone"/> is set — a zone item placed in the zone that locator names.
/// </summary>
public sealed class ContentSeedItem
{
    public Guid Id { get; set; }

    public string ContentType { get; set; } = string.Empty;

    public bool Publish { get; set; } = true;

    public JsonElement Fields { get; set; }

    /// <summary>
    /// The zone a zone item belongs to; null for a top-level item. Omitted from the serialized item when
    /// null, so adding it left every existing item's content hash unchanged.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ContentSeedZoneLocator? Zone { get; set; }

    /// <summary>
    /// The variant culture this item belongs to (BCP 47; empty/omitted for the site's default culture). A variant
    /// item may translate an existing default item (see <see cref="VariantOf"/>) or exist only in its variant.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Culture { get; set; }

    /// <summary>The variant segment (empty/omitted for the default segment; a module stores its segment node id).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Segment { get; set; }

    /// <summary>
    /// The default item this variant translates, as an <c>@seed:{guid}</c> reference (or a raw node id). The variant
    /// starts from that item's current draft and applies only this item's fields. Omitted for a default item and for
    /// an item that exists only in its variant (e.g. a French-only widget).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? VariantOf { get; set; }

    /// <summary>
    /// Fields for the items this item's relations target, by relation name: <c>{"RouteIds": {"navigationName": "…"}}</c>
    /// applies to every target, <c>{"RouteIds": [{"navigationName": "…"}, null]}</c> to the targets in order (null skips
    /// one). The targets (as the item stands before this apply) are saved in this item's variant with the fields
    /// overlaid, before the item itself, so a page translation's publish projects its translated routes.
    /// Omitted when null, so existing items keep their content hash.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, JsonElement>? Related { get; set; }
}
