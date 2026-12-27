namespace WebWayCMS.Caching;

/// <summary>
/// Request headers the public output cache keeps separate answers for, per path prefix (on a segment boundary): a module adds
/// one where its answer depends on the header.
/// </summary>
public sealed class OutputCacheVaryOptions
{
    /// <summary>The header names, comma-separated, by path prefix.</summary>
    public IDictionary<string, string> HeadersByPath { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
