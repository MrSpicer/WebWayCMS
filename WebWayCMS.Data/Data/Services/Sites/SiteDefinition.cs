namespace WebWayCMS.Data.Services.Sites;

/// <summary>A site as declared by configuration or content (a content seed's <c>site</c> block).</summary>
/// <param name="Id">The site's id; a declaration without one is ignored.</param>
/// <param name="Name">The site's name; blank keeps the existing name (or "Default site" for a new one).</param>
/// <param name="Hostnames">The site's host names, the first one primary.</param>
/// <param name="Source">Where it was declared, for log messages.</param>
public sealed record SiteDefinition(Guid Id, string? Name, IReadOnlyList<string> Hostnames, string Source)
{
    /// <summary>
    /// The languages the declaration enables. Empty means the declaration does not mention cultures (the existing
    /// ones are left alone); one entry is the default (<see cref="SiteCultureDefinition.IsDefault"/>).
    /// </summary>
    public IReadOnlyList<SiteCultureDefinition> Cultures { get; init; } = [];
}
