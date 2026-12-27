using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.ContentDelivery;

/// <summary>
/// What holds for every request to the API, before the output cache: it is not found while the API is off (a site can turn it
/// off for itself, never on), and it is answered as an anonymous visitor's, so that an answer never depends on who asks and a
/// signed-in editor shares the cached one.
/// </summary>
internal sealed class ContentDeliveryMiddleware
{
    public const string SwitchedOff = "The content delivery API is off for this host or site.";

    private readonly RequestDelegate _next;
    private readonly IOptionsMonitor<ContentDeliveryOptions> _options;

    public ContentDeliveryMiddleware(RequestDelegate next, IOptionsMonitor<ContentDeliveryOptions> options)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public Task InvokeAsync(HttpContext context, ISiteSettings settings)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);
        if (!_options.CurrentValue.Enabled
            || (bool.TryParse(settings.Get(ContentDeliveryOptions.EnabledKey), out var site) && !site))
            return ContentDeliveryProblems.WriteAsync(context.Response, StatusCodes.Status404NotFound, SwitchedOff);

        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        // Callbacks run last-registered first: this one runs after the CORS step's, which names the origin only in an answer to an
        // allowed one. A shared cache must keep the others apart from it too.
        context.Response.OnStarting(() =>
        {
            var vary = context.Response.Headers.GetCommaSeparatedValues(HeaderNames.Vary);
            if (!vary.Contains(HeaderNames.Origin, StringComparer.OrdinalIgnoreCase))
                context.Response.Headers.SetCommaSeparatedValues(HeaderNames.Vary, [.. vary, HeaderNames.Origin]);
            return Task.CompletedTask;
        });
        return _next(context);
    }
}
