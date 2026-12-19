using System.Security.Claims;

namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>The default <see cref="ICatalogGuard"/>: no extra policy beyond the caller checks.</summary>
public sealed class AllowAllCatalogGuard : ICatalogGuard
{
    public Task<CatalogGuardDecision> CheckAsync(CatalogOperation operation, ClaimsPrincipal? actor, CancellationToken ct = default)
        => Task.FromResult(CatalogGuardDecision.Allow);
}
