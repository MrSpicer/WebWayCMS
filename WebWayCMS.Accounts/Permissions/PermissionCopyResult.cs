namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// A copied role: whether it was created (else <see cref="ErrorMessage"/>), how many rules were copied, and how many were left
/// out because the user may not grant them or manage their scope.
/// </summary>
public sealed record PermissionCopyResult(bool Success, string? ErrorMessage, int Copied = 0, int LeftOut = 0);
