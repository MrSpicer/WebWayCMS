namespace WebWayCMS;

/// <summary>Configuration for themes. <see cref="Ignore"/> is <c>Admin</c>, <c>Public</c> or <c>All</c>.</summary>
public sealed class ThemesOptions
{
    public const string SectionName = "Themes";

    public string? Ignore { get; set; }

    public bool Ignores(bool admin)
    {
        var value = Ignore?.Trim();
        if (string.IsNullOrEmpty(value))
            return false;
        if (value.Equals("All", StringComparison.OrdinalIgnoreCase))
            return true;
        if (value.Equals("Admin", StringComparison.OrdinalIgnoreCase))
            return admin;
        if (value.Equals("Public", StringComparison.OrdinalIgnoreCase))
            return !admin;
        return false;
    }
}
