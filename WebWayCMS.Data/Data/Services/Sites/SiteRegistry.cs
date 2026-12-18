using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <summary>
/// Memoizes the default site's id and enabled cultures. The boot step primes them; until then (or in a process that
/// skipped it) the first read loads them in its own scope. Those loads are plain synchronous queries, because the id
/// is read from inside the query filter's parameter evaluation, and they never recurse: <c>Sites</c> and
/// <c>SiteCultures</c> have no query filter. An absent site is not memoized, so the site the boot step creates is seen.
/// </summary>
public sealed class SiteRegistry : ISiteRegistry
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly object _gate = new();
    private Guid? _defaultSiteId;
    private IReadOnlyList<SiteCultureInfo>? _cultures;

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

    public IReadOnlyList<SiteCultureInfo> Cultures
    {
        get
        {
            lock (_gate)
            {
                // The empty answer is memoized too: a default-only site must not query the database on every
                // request. The boot step primes the real list through SetCultures.
                return _cultures ??= LoadCultures();
            }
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

    private IReadOnlyList<SiteCultureInfo> LoadCultures()
    {
        using var scope = _scopeFactory.CreateScope();
        return scope.ServiceProvider.GetRequiredService<CmsDbContext>()
            .Set<SiteCultureDTO>()
            .AsNoTracking()
            .OrderByDescending(c => c.IsDefault)
            .ThenBy(c => c.Order)
            .ThenBy(c => c.Culture)
            .Select(c => new SiteCultureInfo(c.Culture, c.IsDefault, c.Order, c.IsPublic))
            .ToList();
    }

    public void SetDefaultSite(Guid siteId)
    {
        if (siteId == Guid.Empty) throw new ArgumentException("A site id is required.", nameof(siteId));

        lock (_gate)
            _defaultSiteId = siteId;
    }

    public void SetCultures(IReadOnlyList<SiteCultureInfo> cultures)
    {
        ArgumentNullException.ThrowIfNull(cultures);

        lock (_gate)
            _cultures = cultures;
    }
}
