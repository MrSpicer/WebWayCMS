using System.Text.Json;
using System.Text.Json.Serialization;

using WebWayCMS.Content;

namespace WebWayCMS.ContentApi;

/// <summary>
/// How the API writes JSON, whatever the host set for its own controllers: the field names and enum names a write is read with
/// (<see cref="ContentFieldMerger.JsonOptions"/>), so what a read returns can be sent back.
/// </summary>
internal static class ContentApiJson
{
    // A zone's items point back at the zone.
    public static JsonSerializerOptions Options { get; } = new(ContentFieldMerger.JsonOptions) { ReferenceHandler = ReferenceHandler.IgnoreCycles };
}
