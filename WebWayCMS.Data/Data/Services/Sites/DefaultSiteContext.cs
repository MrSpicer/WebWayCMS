namespace WebWayCMS.Data.Services.Sites;

/// <summary>Resolves every scope to the default site (single-site installations).</summary>
public sealed class DefaultSiteContext : ISiteContext
{
    private readonly ISiteRegistry _registry;

    public DefaultSiteContext(ISiteRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public Guid? SiteId => _registry.DefaultSiteId;

    public IReadOnlyList<SiteCultureInfo> Cultures => _registry.Cultures;
}
