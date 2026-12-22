namespace WebWayCMS.Accounts.Permissions;

/// <summary>A column of the matrix: a permission key (<c>*</c> for all) and its English name.</summary>
public sealed record PermissionMatrixColumn(string Permission, string DisplayName);
