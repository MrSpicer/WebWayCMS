namespace WebWayCMS.Data.Services.Permissions;

/// <summary>The holders of a permission rule that are not roles. No role may take one of these names.</summary>
public static class PermissionHolders
{
    /// <summary>Every visitor, signed in or not.</summary>
    public const string Everyone = "Everyone";

    /// <summary>Every signed-in user.</summary>
    public const string SignedIn = "Signed-in users";

    /// <summary>Whether <paramref name="name"/> is one of the reserved holder names (case-insensitive).</summary>
    public static bool IsReserved(string? name)
        => string.Equals(name?.Trim(), Everyone, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name?.Trim(), SignedIn, StringComparison.OrdinalIgnoreCase);
}
