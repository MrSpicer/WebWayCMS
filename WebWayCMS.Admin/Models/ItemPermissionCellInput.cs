namespace WebWayCMS.Models.Permissions;

/// <summary>One changed cell: <see cref="Effect"/> is <c>Allow</c>, <c>Deny</c>, or empty for Inherit.</summary>
public sealed class ItemPermissionCellInput
{
    public string? Role { get; set; }
    public string? Permission { get; set; }
    public string? Effect { get; set; }
}
