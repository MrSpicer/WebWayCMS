namespace WebWayCMS.Services.ContentSeeding;

/// <summary>A seed document's top-level <c>tenant</c> block: a tenant created/synced at boot. The connection string is
/// a configuration key whose value is read once and stored protected in the catalog.</summary>
public sealed class ContentSeedTenant
{
    public Guid Id { get; set; }
    public string? Name { get; set; }
    public string? ConnectionString { get; set; }
}
