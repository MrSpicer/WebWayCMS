using System.Text.Json;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>A top-level block of a content seed document that is not one of its own properties, with the source it came from.</summary>
public sealed record ContentSeedBlock(ContentSeedSource Source, JsonElement Value);
