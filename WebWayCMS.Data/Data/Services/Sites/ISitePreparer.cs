namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Gives sites what the boot gives every site it finds (registrations, code-based routes, the seeded pages, the modules'
/// per-site boot steps), for a site or a tenant's database added while the host runs.
/// </summary>
public interface ISitePreparer
{
    /// <summary>
    /// Prepares <paramref name="siteIds"/> and returns whether every step worked. A failure is logged, never thrown;
    /// where <paramref name="failsTenant"/> it also takes the site's tenant out of service, to be tried again later. Does
    /// nothing (true) while the host is still booting, which prepares every site itself, and on a host that prepares no
    /// databases.
    /// </summary>
    Task<bool> PrepareAsync(IReadOnlyCollection<Guid> siteIds, bool failsTenant, CancellationToken ct = default);
}
