namespace WebWayCMS.Accounts.Permissions;

/// <summary>Whose rights to explain: a role (or a reserved holder) by name, or a user by email.</summary>
public sealed record PermissionExplainSubject(string? RoleName, string? UserEmail);
