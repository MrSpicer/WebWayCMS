using System.Text.Json.Nodes;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// Stores the media files a seed item names with <c>@media:&lt;path&gt;</c> tokens. The Media module implements it;
/// without one the seeder leaves the tokens alone.
/// </summary>
public interface ISeedMediaResolver
{
    /// <summary>Replaces each token with its stored file's content hash; returns the paths that could not be loaded.</summary>
    Task<IReadOnlyList<string>> SubstituteAsync(JsonObject overlay, ContentSeedSource source, CancellationToken ct = default);
}
