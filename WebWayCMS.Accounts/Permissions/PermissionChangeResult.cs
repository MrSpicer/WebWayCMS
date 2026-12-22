namespace WebWayCMS.Accounts.Permissions;

/// <summary>How many cell changes were saved, and why each refused one was refused (English, translated where shown).</summary>
public sealed record PermissionChangeResult(int Applied, IReadOnlyList<string> Errors);
