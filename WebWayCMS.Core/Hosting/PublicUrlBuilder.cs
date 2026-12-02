using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace WebWayCMS.Hosting;

/// <inheritdoc cref="IPublicUrlBuilder"/>
public sealed class PublicUrlBuilder : IPublicUrlBuilder
{
    // Read on use, not in the constructor: resolving the builder never fails; a missing or invalid base URL is
    // reported once at startup (ValidateOnStart) and, outside a started host, only when a link is built.
    private readonly IOptions<PublicUrlOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PublicUrlBuilder(IOptions<PublicUrlOptions> options, IHttpContextAccessor httpContextAccessor)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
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
        var configured = _options.Value.NormalizedBaseUrl();
        if (configured != null)
            return configured;

        var request = _httpContextAccessor.HttpContext?.Request
            ?? throw new InvalidOperationException(
                "No 'PublicUrl:BaseUrl' is configured, and an absolute URL can only be derived from an HTTP request.");
        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}
