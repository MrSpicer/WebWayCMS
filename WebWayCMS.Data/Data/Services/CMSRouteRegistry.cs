using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Registrations;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.Services;

public class CMSRouteRegistry : ICMSRouteRegistry
{
    private static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(60);

    private readonly RegistryCache<IReadOnlyList<CMSRouteDTO>> _cache;

    public CMSRouteRegistry(IServiceScopeFactory scopeFactory, TimeProvider? time = null, ISiteContext? siteContext = null)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        _cache = new RegistryCache<IReadOnlyList<CMSRouteDTO>>(
            "route",
            scopeFactory,
            async (services, ct) => await services.GetRequiredService<ICMSRouteService>().GetActiveRoutesAsync(ct),
            Array.Empty<CMSRouteDTO>(),
            TimeToLive,
            time: time,
            siteContext: siteContext);
    }

    public IReadOnlyList<CMSRouteDTO> GetActiveRoutes() => _cache.Get();

    public Task<IReadOnlyList<CMSRouteDTO>> GetActiveRoutesAsync(CancellationToken ct = default) => _cache.GetAsync(ct);

    public void Invalidate() => _cache.Invalidate();
}
