using Microsoft.AspNetCore.Authorization;

namespace WebWayCMS.Services.Permissions;

/// <summary>An endpoint needs <see cref="Permission"/> on the current site (<see cref="PermissionAuthorizationHandler"/>).</summary>
public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
