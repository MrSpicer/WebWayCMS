using System.Security.Claims;

namespace WebWayCMS.Data.Services.Tenancy;

/// <summary>One catalog/topology write for guards to inspect.</summary>
public sealed record CatalogOperation(string Action, Guid? TenantId = null, Guid? SiteId = null);

/// <summary>The result of a catalog guard: allow, or refuse with a message.</summary>
public sealed record CatalogGuardDecision(bool Allowed, string? Message = null)
{
    public static CatalogGuardDecision Allow { get; } = new(true);
    public static CatalogGuardDecision Deny(string message) => new(false, message);
}

/// <summary>Policy hook for tenant/site/configuration writes (a later module can refuse with a reason).</summary>
public interface ICatalogGuard
{
    Task<CatalogGuardDecision> CheckAsync(CatalogOperation operation, ClaimsPrincipal? actor, CancellationToken ct = default);
}
