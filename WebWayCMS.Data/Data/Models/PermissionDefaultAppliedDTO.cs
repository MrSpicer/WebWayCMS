namespace WebWayCMS.Data.Models;

/// <summary>
/// A declared default permission rule that was stored once (main database only). A default is added at boot only while it
/// has no row here, so one an admin deleted never comes back.
/// </summary>
public record PermissionDefaultAppliedDTO
{
    public const int KeyMaxLength = 700;

    /// <summary>The default rule's key (<c>PermissionDefaultRule.Key</c>).</summary>
    public string Key { get; set; } = string.Empty;

    public DateTime AppliedUtc { get; set; }
}
