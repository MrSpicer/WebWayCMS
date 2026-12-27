using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.ContentApi;

/// <summary>
/// The rules of every call, after the policy let its caller in: a token call needs the switch
/// (<see cref="ContentApiOptions.Enabled"/>, which a site can turn off for itself, never on), a write signed in by cookie needs the
/// antiforgery token (<c>WebWayAdmin.request</c> sends it), and <c>If-Match</c> is refused where nothing checks it.
/// Its texts are for programs, so they stay English, as MCP's do.
/// </summary>
internal sealed class ContentApiRequestFilter : IAsyncAuthorizationFilter
{
    public const string SwitchedOff =
        "API tokens may not use the content API here: 'ContentApi:Enabled' is off for this host or site.";

    public const string AntiforgeryMissing = "A change signed in by cookie needs the antiforgery token.";

    public const string IfMatchNotChecked = "If-Match is not supported here: this change does not check a version.";

    private readonly IOptionsMonitor<ContentApiOptions> _options;
    private readonly IAntiforgery _antiforgery;
    private readonly ISiteSettings _settings;

    public ContentApiRequestFilter(IOptionsMonitor<ContentApiOptions> options, IAntiforgery antiforgery, ISiteSettings settings)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _antiforgery = antiforgery ?? throw new ArgumentNullException(nameof(antiforgery));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";

        var byToken = http.User.HasClaim(c => c.Type == PermissionSubject.TokenIdClaim);
        if (byToken && !TokensAllowed())
        {
            context.Result = ContentApiProblems.Result(StatusCodes.Status403Forbidden, SwitchedOff);
            return;
        }

        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
            return;

        if (!byToken && !await _antiforgery.IsRequestValidAsync(http))
            context.Result = ContentApiProblems.Result(StatusCodes.Status400BadRequest, AntiforgeryMissing);
        else if (!StringValues.IsNullOrEmpty(http.Request.Headers.IfMatch)
                 && !context.ActionDescriptor.EndpointMetadata.OfType<HonorsIfMatchAttribute>().Any())
            context.Result = ContentApiProblems.Result(StatusCodes.Status400BadRequest, IfMatchNotChecked);
    }

    private bool TokensAllowed()
        => _options.CurrentValue.Enabled
           && !(bool.TryParse(_settings.Get(ContentApiOptions.EnabledKey), out var site) && !site);
}
