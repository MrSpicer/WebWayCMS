using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Hosting;

/// <inheritdoc cref="IPublicUrlBuilder"/>
public sealed class PublicUrlBuilder : IPublicUrlBuilder
{
    // Read on use, not in the constructor: resolving the builder never fails; a missing or invalid base URL is
    // reported once at startup (ValidateOnStart) and, outside a started host, only when a link is built.
    private readonly IOptions<PublicUrlOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ISiteSettings? _siteSettings;
    private readonly ISiteContext? _siteContext;
    private readonly ISiteRegistry? _siteRegistry;

    public PublicUrlBuilder(
        IOptions<PublicUrlOptions> options,
        IHttpContextAccessor httpContextAccessor,
        ISiteSettings? siteSettings = null,
        ISiteContext? siteContext = null,
        ISiteRegistry? siteRegistry = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
        _siteSettings = siteSettings;
        _siteContext = siteContext;
        _siteRegistry = siteRegistry;
    }

    /// <inheritdoc/>
    public string Absolute(string appRelativePath)
    {
        ArgumentNullException.ThrowIfNull(appRelativePath);
        var path = appRelativePath.Length == 0 || appRelativePath[0] is '/' or '?' ? appRelativePath : "/" + appRelativePath;
        return Origin() + path;
    }

    /// <inheritdoc/>
    public string AbsoluteFromRequestPath(string pathIncludingPathBase)
    {
        ArgumentNullException.ThrowIfNull(pathIncludingPathBase);
        var pathBase = _httpContextAccessor.HttpContext?.Request.PathBase.Value;
        var path = !string.IsNullOrEmpty(pathBase)
                   && pathIncludingPathBase.StartsWith(pathBase, StringComparison.OrdinalIgnoreCase)
                   && (pathIncludingPathBase.Length == pathBase.Length || pathIncludingPathBase[pathBase.Length] is '/' or '?')
            ? pathIncludingPathBase[pathBase.Length..]
            : pathIncludingPathBase;
        return Absolute(path);
    }

    // The configured base URL; without one (Development only, enforced at startup) the request's own origin.
    private string Origin()
    {
        var configured = _siteSettings?.Get("PublicUrl:BaseUrl") is { Length: > 0 } siteValue
            ? new PublicUrlOptions { BaseUrl = siteValue }.NormalizedBaseUrl()
            : _options.Value.NormalizedBaseUrl();
        if (configured != null)
            return configured;

        Guid? site = null;
        try
        {
            site = _siteContext?.SiteId;
        }
        catch (InvalidOperationException)
        {
        }
        if (_siteRegistry?.PrimaryHostname(site) is { Length: > 0 } primary)
            return $"https://{primary}";

        var request = _httpContextAccessor.HttpContext?.Request
            ?? throw new InvalidOperationException(
                "No 'PublicUrl:BaseUrl' is configured, and an absolute URL can only be derived from an HTTP request.");
        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}
