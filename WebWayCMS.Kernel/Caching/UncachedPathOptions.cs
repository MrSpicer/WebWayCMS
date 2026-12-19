namespace WebWayCMS.Caching;

/// <summary>
/// Path prefixes (on a segment boundary) whose responses never enter the public output cache, on top of the kernel's
/// own. A module adds the ones it serves per user or caches its own way.
/// </summary>
public sealed class UncachedPathOptions
{
    public ISet<string> Paths { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
