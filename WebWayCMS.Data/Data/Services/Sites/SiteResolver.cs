using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Data.Services.Sites;

/// <inheritdoc cref="ISiteResolver"/>
public sealed class SiteResolver : ISiteResolver
{
    private readonly ISiteRegistry _registry;
    private readonly UnknownHostMode _unknownHost;
    private readonly HashSet<Guid> _served;

    public SiteResolver(ISiteRegistry registry, IOptions<SiteOptions> options, IOptions<TenancyOptions>? tenancy = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _unknownHost = (options ?? throw new ArgumentNullException(nameof(options))).Value.UnknownHost;
        _served = (tenancy?.Value.Served ?? [])
            .Select(s => Guid.TryParse(s, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToHashSet();
    }

    public SiteResolution Resolve(HostString host)
    {
        if (Find(host.Value ?? string.Empty) is { } exact)
            return Serves(exact) ? Known(exact) : Refused();
        if (host.Port.HasValue && Find(host.Host) is { } bare)
            return Serves(bare) ? Known(bare) : Refused();

        // An unknown name never counts as an admin name: once any name is set apart for the admin or the public
        // site, only a declared name serves the admin paths.
        return _unknownHost == UnknownHostMode.NotFound
            ? Refused()
            : _registry.DefaultSiteId is { } defaultSite && !IsServed(defaultSite)
                ? Refused()
                : new SiteResolution(_registry.DefaultSiteId, null, ServesAdmin: !_registry.UsesHostnameKinds, IsRefused: false);
    }

    public SiteResolution Resolve(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return SiteResolution.Of(context) ?? Resolve(context.Request.Host).StoreOn(context);
    }

    private SiteHostnameInfo? Find(string hostname)
        => SiteHostnames.Normalize(hostname.TrimEnd('.')) is { } normalized ? _registry.FindHostname(normalized) : null;

    private bool Serves(SiteHostnameInfo hostname)
        => IsServed(hostname.SiteId);

    private bool IsServed(Guid siteId)
        => _served.Count == 0 || _served.Contains(siteId)
           || (_registry.TenantOfSite(siteId) is { } tenant && _served.Contains(tenant));

    private static SiteResolution Known(SiteHostnameInfo hostname)
        => new(hostname.SiteId, hostname.Kind, ServesAdmin: hostname.Kind != SiteHostnameKind.Public, IsRefused: false);

    private static SiteResolution Refused()
        => new(null, null, ServesAdmin: false, IsRefused: true);
}
