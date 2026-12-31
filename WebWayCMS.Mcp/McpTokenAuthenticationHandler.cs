using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using WebWayCMS.Accounts.Tokens;
using WebWayCMS.Data.Services;
using WebWayCMS.Hosting;

namespace WebWayCMS.Mcp;

/// <summary>
/// <see cref="ApiTokenAuthenticationHandler"/> for the <c>/mcp</c> endpoint, whose policy accepts only this scheme, so a browser
/// cookie can't authenticate MCP.
/// </summary>
/// <remarks>
/// Responses follow the MCP authorization spec's resource-server shape (the server verifies tokens it did not issue through any
/// OAuth flow): every challenge names the protected resource metadata URL.
/// </remarks>
[ExcludeFromCodeCoverage]
internal sealed class McpTokenAuthenticationHandler : ApiTokenAuthenticationHandler
{
    public new const string SchemeName = McpAuthentication.SchemeName;

    /// <summary>RFC 9728 protected resource metadata path, served by the SDK's MCP authentication handler.</summary>
    public const string ResourceMetadataPath = "/.well-known/oauth-protected-resource";

    private readonly IPublicUrlBuilder _publicUrls;

    public McpTokenAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IApiTokenService tokens,
        UserManager<IdentityUser> users,
        IUserClaimsPrincipalFactory<IdentityUser> principals,
        ApiTokenFailureThrottle throttle,
        IEnumerable<ApiTokenUse> uses,
        IPublicUrlBuilder publicUrls)
        : base(options, logger, encoder, tokens, users, principals, throttle, uses)
    {
        _publicUrls = publicUrls ?? throw new ArgumentNullException(nameof(publicUrls));
    }

    protected override string ChallengeParameter => $"resource_metadata=\"{_publicUrls.AbsoluteForAdmin(ResourceMetadataPath)}\"";
}
