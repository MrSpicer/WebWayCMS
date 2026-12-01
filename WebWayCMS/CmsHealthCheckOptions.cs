namespace WebWayCMS;

/// <summary>
/// Health endpoint settings, bound from the "HealthChecks" configuration section. Both deployment modes map two
/// anonymous endpoints: <see cref="LivePath"/> (liveness: the process answers, no checks run) and
/// <see cref="ReadyPath"/> (readiness: the CMS database is reachable). Migrations and seeding finish before the
/// host starts listening, so any answer at all also means startup completed. The responses are plain
/// <c>Healthy</c>/<c>Unhealthy</c> text (200/503) with no exception details, and are never cached.
/// </summary>
public sealed class CmsHealthCheckOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "HealthChecks";

    /// <summary>The tag of the checks <see cref="ReadyPath"/> runs.</summary>
    public const string ReadyTag = "ready";

    /// <summary>Whether the endpoints are mapped. Defaults to true.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The liveness endpoint path. Defaults to <c>/healthz/live</c>.</summary>
    public string LivePath { get; set; } = "/healthz/live";

    /// <summary>The readiness endpoint path. Defaults to <c>/healthz/ready</c>.</summary>
    public string ReadyPath { get; set; } = "/healthz/ready";

    /// <summary>
    /// Whether both paths are distinct, rooted (<c>/…</c>), and single-slash local paths with no query or fragment.
    /// </summary>
    public bool IsValid()
        => IsLocalPath(LivePath) && IsLocalPath(ReadyPath)
           && !string.Equals(LivePath.TrimEnd('/'), ReadyPath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="path"/> lies on or under <see cref="LivePath"/> or <see cref="ReadyPath"/>.</summary>
    public bool IsHealthPath(string? path)
        => OnSegment(path, LivePath) || OnSegment(path, ReadyPath);

    private static bool IsLocalPath(string? path)
        => !string.IsNullOrWhiteSpace(path)
           && path.Length > 1
           && path[0] == '/'
           && !path.StartsWith("//", StringComparison.Ordinal)
           && path.IndexOfAny(['?', '#', '\\', ' ']) < 0;

    private static bool OnSegment(string? path, string prefix)
    {
        if (string.IsNullOrEmpty(path))
            return false;
        prefix = prefix.TrimEnd('/');
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
               && (path.Length == prefix.Length || path[prefix.Length] == '/');
    }
}
