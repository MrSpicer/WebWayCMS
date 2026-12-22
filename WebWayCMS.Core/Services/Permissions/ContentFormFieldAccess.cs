namespace WebWayCMS.Services.Permissions;

/// <summary>
/// The form properties a user may not see (<see cref="Hidden"/>: never rendered or sent) and may see but not change
/// (<see cref="ReadOnly"/>: rendered locked), by property name.
/// </summary>
public sealed record ContentFormFieldAccess(IReadOnlyList<string> Hidden, IReadOnlyList<string> ReadOnly)
{
    /// <summary>Every field visible and editable.</summary>
    public static ContentFormFieldAccess Open { get; } = new([], []);
}
