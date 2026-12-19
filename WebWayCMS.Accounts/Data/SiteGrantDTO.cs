namespace WebWayCMS.Data.Models;

/// <summary>A role granted to a user at system, tenant or site scope. Role names are global (AspNetRoles); access is
/// decided by the effective grants of the user for the request's site.</summary>
public record SiteGrantDTO
{
    public Guid Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    public string RoleName { get; set; } = string.Empty;

    public SiteGrantScope Scope { get; set; }

    /// <summary>The tenant id or site id the grant applies to; null for a system grant.</summary>
    public Guid? ScopeId { get; set; }
}
