using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Startup;

/// <summary>
/// Resolves the current user id from the name identifier claim of the <see cref="UserActorScope"/> principal, else
/// the request's.
/// </summary>
internal sealed class HttpContentUserContext : IContentUserContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContentUserContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    public Guid? CurrentUserId
    {
        get
        {
            var user = UserActorScope.Principal ?? _httpContextAccessor.HttpContext?.User;
            var id = user?.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(id, out var guid) ? guid : null;
        }
    }
}
