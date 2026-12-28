using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

using WebWayCMS.Accounts.Tokens;

namespace WebWayCMS.ContentApi;

/// <summary>
/// Signs a request in by its API token when it has an <c>Authorization</c> header, else by the admin's cookie. Never by both: a
/// limited token sent along with an Admin's cookie would otherwise gain the Admin's rights. It never redirects to the login
/// page: a refusal is a 401, 403 or 429 with a problem document.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Authentication wiring; validated by running a host.")]
internal sealed class ContentApiAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ContentApi";

    public ContentApiAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        => Context.AuthenticateAsync(Request.Headers.ContainsKey(HeaderNames.Authorization)
            ? ApiTokenAuthenticationHandler.SchemeName
            : IdentityConstants.ApplicationScheme);

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        await Context.ChallengeAsync(ApiTokenAuthenticationHandler.SchemeName, properties);
        await ContentApiProblems.WriteAsync(Response, Response.StatusCode == StatusCodes.Status429TooManyRequests
            ? "Too many failed sign-in attempts. Try again in a minute."
            : "Send a valid API token as 'Authorization: Bearer <token>', or sign in to the admin.");
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        await Context.ForbidAsync(ApiTokenAuthenticationHandler.SchemeName, properties);
        await ContentApiProblems.WriteAsync(Response,
            $"This needs the '{ContentApiPermissions.Use}' permission on this site and, with a token, one that works on this site.");
    }
}
