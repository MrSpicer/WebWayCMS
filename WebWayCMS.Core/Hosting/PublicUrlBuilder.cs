using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Hosting;

/// <inheritdoc cref="IPublicUrlBuilder"/>
public sealed class PublicUrlBuilder : IPublicUrlBuilder
{
    // Read on use, not in the constructor: resolving the builder never fails; an invalid or missing
    // address is reported once at startup, and again when a link is built.
    private readonly IOptions<PublicUrlOptions> _options;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ISiteSettings? _siteSettings;
    private readonly ISiteContext? _siteContext;
    private readonly ISiteRegistry? _siteRegistry;
    private readonly IHostEnvironment? _environment;

    public PublicUrlBuilder(
        IOptions<PublicUrlOptions> options,
        IHttpContextAccessor httpContextAccessor,
        ISiteSettings? siteSettings = null,
        ISiteContext? siteContext = null,
        ISiteRegistry? siteRegistry = null,
        IHostEnvironment? environment = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
        _siteSettings = siteSettings;
        _siteContext = siteContext;
        _siteRegistry = siteRegistry;
        _environment = environment;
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

    // The configured base URL, else the site's host name; without either, in Development only, the request's own origin.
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

        // Never the client-chosen host outside Development: a forged one would end up in a password reset link.
        var request = (_environment?.IsDevelopment() == false ? null : _httpContextAccessor.HttpContext?.Request)
            ?? throw new InvalidOperationException(
                "No 'PublicUrl:BaseUrl' is configured, and the site has no host name; only in Development is the HTTP request's own origin used.");
        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}
