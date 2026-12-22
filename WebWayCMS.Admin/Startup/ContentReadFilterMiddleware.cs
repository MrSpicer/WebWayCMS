using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS;

/// <summary>
/// Admin mode only: filters the content lists, pickers and counts a signed-in user's GET or HEAD request reads to the
/// items they may view (<see cref="IContentPermissionFilters.Use"/>). Other methods write, and a write and its cascades must see
/// every item, so they are never filtered here.
/// </summary>
public sealed class ContentReadFilterMiddleware
{
    private readonly RequestDelegate _next;

    public ContentReadFilterMiddleware(RequestDelegate next)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
    }

    public async Task InvokeAsync(HttpContext context, IContentPermissionFilters filters)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(filters);

        var safe = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
        if (!safe || context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        using (filters.Use())
            await _next(context);
    }
}
