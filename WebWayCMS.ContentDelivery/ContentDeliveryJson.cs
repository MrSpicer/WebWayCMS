using System.Text.Json;

using WebWayCMS.Content;

namespace WebWayCMS.ContentDelivery;

/// <summary>How the API writes JSON, whatever the host set for its own controllers: camelCase names and enum names.</summary>
internal static class ContentDeliveryJson
{
    public static JsonSerializerOptions Options { get; } = new(ContentFieldMerger.JsonOptions);
}
