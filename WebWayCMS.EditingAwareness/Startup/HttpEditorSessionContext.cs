using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

using WebWayCMS.Accounts.Tokens;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Editing;
using WebWayCMS.Mcp;

namespace WebWayCMS.Startup;

/// <summary>
/// The editor page behind the current request: the session id an admin script sends as the
/// <see cref="HeaderName"/> header (every <c>WebWayAdmin.request</c>) or a native form post carries as the
/// <see cref="FormFieldName"/> field (added by <c>admin.js</c> on submit). Only a form the request has already read is
/// looked at, so this never reads a request body. The channel is MCP for a principal signed in by the MCP token
/// scheme, the API for one signed in by the general API token scheme, the admin for any other signed-in request.
/// </summary>
internal sealed class HttpEditorSessionContext : IEditorSessionContext
{
    /// <summary>The request header carrying the editor page's session id.</summary>
    public const string HeaderName = "X-WebWay-Editor-Session";

    /// <summary>The form field carrying the editor page's session id on a native form post.</summary>
    public const string FormFieldName = "__wwEditorSession";

    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpEditorSessionContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    public Guid? EditorSessionId
    {
        get
        {
            var context = _httpContextAccessor.HttpContext;
            if (context is null)
                return null;

            string? value = context.Request.Headers[HeaderName];
            if (string.IsNullOrEmpty(value))
                value = context.Features.Get<IFormFeature>()?.Form?[FormFieldName];

            return Guid.TryParse(value, out var id) && id != Guid.Empty ? id : null;
        }
    }

    public ContentActivitySource Via
    {
        get
        {
            var identity = _httpContextAccessor.HttpContext?.User.Identity;
            if (identity?.IsAuthenticated != true)
                return ContentActivitySource.Other;

            return identity.AuthenticationType switch
            {
                McpAuthentication.SchemeName => ContentActivitySource.Mcp,
                ApiTokenAuthenticationHandler.SchemeName => ContentActivitySource.Api,
                _ => ContentActivitySource.Admin,
            };
        }
    }
}
