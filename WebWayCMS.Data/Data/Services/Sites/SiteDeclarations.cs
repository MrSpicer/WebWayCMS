namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Combines what several sources declare about the sites, so the site step and the content seeder agree on which sites
/// are declared and which one is the default.
/// </summary>
public static class SiteDeclarations
{
    /// <summary>
    /// One definition per declared site, in declaration order, exactly one of them the default: the first marked
    /// <see cref="SiteDefinition.IsDefault"/>, else the first. Several declarations of one site add up: its name, host
    /// names, cultures, themes, tenant and each setting come from the first declaration that has them, so a second file can name the site its
    /// content belongs to by id alone. Declarations without an id are dropped.
    /// </summary>
    public static IReadOnlyList<SiteDefinition> Merge(IReadOnlyList<SiteDefinition> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);

        var sites = declared
            .Where(d => d.Id != Guid.Empty)
            .GroupBy(d => d.Id)
            .Select(g => g.Aggregate((merged, next) =>
            {
                var hostnames = merged.Hostnames.Count > 0 ? merged : next;
                return merged with
                {
                    Name = string.IsNullOrWhiteSpace(merged.Name) ? next.Name : merged.Name,
                    Hostnames = hostnames.Hostnames,
                    HostnameKinds = hostnames.HostnameKinds,
                    Cultures = merged.Cultures.Count > 0 ? merged.Cultures : next.Cultures,
                    IsDefault = merged.IsDefault || next.IsDefault,
                    PublicTheme = merged.PublicTheme ?? next.PublicTheme,
                    AdminTheme = merged.AdminTheme ?? next.AdminTheme,
                    TenantId = merged.TenantId ?? next.TenantId,
                    Settings = merged.Settings.Concat(next.Settings).DistinctBy(s => s.Key, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase),
                };
            }))
            .ToList();

        var defaultId = (sites.Find(s => s.IsDefault) ?? sites.FirstOrDefault())?.Id;
        return sites.Select(s => s with { IsDefault = s.Id == defaultId }).ToList();
    }
}
