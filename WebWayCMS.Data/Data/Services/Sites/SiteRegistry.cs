using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Memoizes the default site's id. The boot step primes it; until then (or in a process that skipped it) the first
/// read loads it in its own scope. That load is a plain synchronous query, because the id is read from inside the
/// query filter's parameter evaluation, and it never recurses: <c>Sites</c> has no query filter. An absent site is
/// not memoized, so the site the boot step creates is seen.
/// </summary>
public sealed class SiteRegistry : ISiteRegistry
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly object _gate = new();
    private Guid? _defaultSiteId;

    public SiteRegistry(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
    }

    public Guid? DefaultSiteId
    {
        get
        {
            lock (_gate)
                return _defaultSiteId ??= LoadDefaultSiteId();
        }
    }

    private Guid? LoadDefaultSiteId()
    {
        using var scope = _scopeFactory.CreateScope();
        return scope.ServiceProvider.GetRequiredService<CmsDbContext>()
            .Set<SiteDTO>()
            .AsNoTracking()
            .Where(s => s.IsDefault)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefault();
    }

    public void SetDefaultSite(Guid siteId)
    {
        if (siteId == Guid.Empty) throw new ArgumentException("A site id is required.", nameof(siteId));

        lock (_gate)
            _defaultSiteId = siteId;
    }
}
