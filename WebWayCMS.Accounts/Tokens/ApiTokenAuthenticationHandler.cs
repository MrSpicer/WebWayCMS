using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Accounts.Tokens;

/// <summary>
/// Authenticates a request from a personal access token (<c>Authorization: Bearer wwc_…</c>) and builds the token owner's
/// principal, roles included, from the database on every request, so a role change, a lockout or a revoke takes effect on the
/// next call. Never a default scheme: only an endpoint whose policy names it accepts a token, so a token can't authenticate the
/// admin UI. A module with an endpoint of its own kind derives from it under its own scheme name, which tells its calls apart.
/// </summary>
/// <remarks>
/// A challenge is a 401 with <c>WWW-Authenticate: Bearer</c> (with the code <c>invalid_token</c> when a token was presented), a
/// refusal a 403 with the code <c>insufficient_scope</c>, and a failed token gets 429 once its client has too many failed
/// attempts, counted over every scheme. The token logic lives in the unit-tested <see cref="IApiTokenService"/>; this is
/// wiring, validated by running.
/// </remarks>
[ExcludeFromCodeCoverage]
public class ApiTokenAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    /// <summary>The scheme, and the identity's authentication type, of a token used outside a module's own scheme.</summary>
    public const string SchemeName = "ApiToken";

    private const string ThrottledItemKey = "WebWayCMS:ApiTokenThrottled";
    private const string BearerPrefix = "Bearer ";

    private readonly IApiTokenService _tokens;
    private readonly UserManager<IdentityUser> _users;
    private readonly IUserClaimsPrincipalFactory<IdentityUser> _principals;
    private readonly ApiTokenFailureThrottle _throttle;
    private readonly IEnumerable<ApiTokenUse> _uses;

    public ApiTokenAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IApiTokenService tokens,
        UserManager<IdentityUser> users,
        IUserClaimsPrincipalFactory<IdentityUser> principals,
        ApiTokenFailureThrottle throttle,
        IEnumerable<ApiTokenUse> uses)
        : base(options, logger, encoder)
    {
        _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _principals = principals ?? throw new ArgumentNullException(nameof(principals));
        _throttle = throttle ?? throw new ArgumentNullException(nameof(throttle));
        _uses = uses ?? throw new ArgumentNullException(nameof(uses));
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        // The throttle is consulted only after a token failed: a blocked address (often a shared NAT or
        // proxy egress) still lets its valid tokens through, and only the bad ones get 429.
        var client = Context.Connection.RemoteIpAddress?.ToString();
        var token = await _tokens.ValidateAsync(header[BearerPrefix.Length..].Trim(), Context.RequestAborted);
        if (token == null)
        {
            if (_throttle.IsBlocked(client))
            {
                Context.Items[ThrottledItemKey] = true;
                return AuthenticateResult.Fail("Too many failed authentication attempts.");
            }

            _throttle.RecordFailure(client);
            Serilog.Log.ForContext<ApiTokenAuthenticationHandler>()
                .Warning("Rejected a request ({Scheme}) with an unknown, revoked or expired token from {Client}", Scheme.Name, client);
            return AuthenticateResult.Fail("The access token is invalid, revoked or expired.");
        }

        var user = await _users.FindByIdAsync(token.UserId);
        if (user == null || await _users.IsLockedOutAsync(user))
            return AuthenticateResult.Fail("The token's user is missing or locked out.");

        // Same rule as a cookie sign-in (RequireConfirmedEmail): an admin email change unconfirms the account,
        // and its tokens stop working until the new address is confirmed.
        if (!await _users.IsEmailConfirmedAsync(user))
            return AuthenticateResult.Fail("The token's user has not confirmed their email address.");

        var principal = await _principals.CreateAsync(user);
        var claims = principal.Claims.Append(new Claim(PermissionSubject.TokenIdClaim, token.Id.ToString()));
        // A limited token may use only its permissions (and what a token exists for, when its user may); a check asks both.
        if (token.Permissions != null)
            claims = claims.Append(new Claim(
                PermissionSubject.TokenPermissionsClaim, string.Join(' ', _uses.Select(u => u.Permission).Prepend(token.Permissions))));
        var identity = new ClaimsIdentity(
            claims,
            Scheme.Name,
            ClaimTypes.Name,
            ClaimTypes.Role);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Context.Items.ContainsKey(ThrottledItemKey))
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            Response.Headers.RetryAfter = ((int)ApiTokenFailureThrottle.Window.TotalSeconds).ToString();
            return;
        }

        // RFC 6750 §3.1: no error code when the request carried no credentials.
        var result = await HandleAuthenticateOnceSafeAsync();
        var code = result.Failure != null ? "invalid_token" : null;
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = BearerChallenge(code);
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        Response.Headers.WWWAuthenticate = BearerChallenge("insufficient_scope");
        return Task.CompletedTask;
    }

    /// <summary>An extra parameter of every <c>WWW-Authenticate</c> header (<c>name="value"</c>); none by default.</summary>
    protected virtual string? ChallengeParameter => null;

    private string BearerChallenge(string? code)
    {
        var parameters = new[] { code == null ? null : $"error=\"{code}\"", ChallengeParameter }.OfType<string>().ToList();
        return parameters.Count == 0 ? "Bearer" : $"Bearer {string.Join(", ", parameters)}";
    }
}
