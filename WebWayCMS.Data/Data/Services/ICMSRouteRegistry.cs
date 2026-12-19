using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The current site's active route rows, cached for a short time. Callers that can await use <see cref="GetActiveRoutesAsync"/>,
/// which never blocks a thread on the database; <see cref="GetActiveRoutes"/> is for synchronous callers only.
/// </summary>
public interface ICMSRouteRegistry
{
    IReadOnlyList<CMSRouteDTO> GetActiveRoutes();
    Task<IReadOnlyList<CMSRouteDTO>> GetActiveRoutesAsync(CancellationToken ct = default);
    void Invalidate();
}
