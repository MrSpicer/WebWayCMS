using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Startup;

/// <summary>
/// The actor of a content action: the system inside a system scope, else the <see cref="UserActorScope"/> user, else
/// the request's signed-in user (a cookie session or an MCP token's principal), else anonymous (e.g. at boot).
/// </summary>
internal sealed class HttpContentActorContext : IContentActorContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContentActorContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    public ContentActor Current
    {
        get
        {
            if (SystemActorScope.IsActive)
                return ContentActor.System;

            // Work done on a user's behalf outside a request (scheduled publishing) acts as that user.
            var user = UserActorScope.Principal ?? _httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
                return ContentActor.Anonymous;

            var id = user.FindFirstValue(ClaimTypes.NameIdentifier);
            return new ContentActor(Guid.TryParse(id, out var guid) ? guid : null, user, false);
        }
    }

    public IDisposable UseSystem() => SystemActorScope.Begin();
}
