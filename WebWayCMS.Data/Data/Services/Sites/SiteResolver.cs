using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Sites;

/// <inheritdoc cref="ISiteResolver"/>
public sealed class SiteResolver : ISiteResolver
{
    private readonly ISiteRegistry _registry;
    private readonly UnknownHostMode _unknownHost;

    public SiteResolver(ISiteRegistry registry, IOptions<SiteOptions> options)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _unknownHost = (options ?? throw new ArgumentNullException(nameof(options))).Value.UnknownHost;
    }

    public SiteResolution Resolve(HostString host)
    {
        if (Find(host.Value ?? string.Empty) is { } exact)
            return Known(exact);
        if (host.Port.HasValue && Find(host.Host) is { } bare)
            return Known(bare);

        // An unknown name never counts as an admin name: once any name is set apart for the admin or the public
        // site, only a declared name serves the admin paths.
        return _unknownHost == UnknownHostMode.NotFound
            ? new SiteResolution(null, null, ServesAdmin: false, IsRefused: true)
            : new SiteResolution(_registry.DefaultSiteId, null, ServesAdmin: !_registry.UsesHostnameKinds, IsRefused: false);
    }

    public SiteResolution Resolve(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return SiteResolution.Of(context) ?? Resolve(context.Request.Host).StoreOn(context);
    }

    private SiteHostnameInfo? Find(string hostname)
        => SiteHostnames.Normalize(hostname.TrimEnd('.')) is { } normalized ? _registry.FindHostname(normalized) : null;

    private static SiteResolution Known(SiteHostnameInfo hostname)
        => new(hostname.SiteId, hostname.Kind, ServesAdmin: hostname.Kind != SiteHostnameKind.Public, IsRefused: false);
}
