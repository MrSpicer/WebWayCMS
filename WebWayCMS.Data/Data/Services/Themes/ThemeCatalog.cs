namespace WebWayCMS.Data.Services.Themes;

public sealed class ThemeCatalog : IThemeCatalog
{
    public ThemeCatalog(IEnumerable<InstalledTheme> themes)
    {
        ArgumentNullException.ThrowIfNull(themes);
        Themes = themes.ToList();
    }

    public IReadOnlyList<InstalledTheme> Themes { get; }

    public InstalledTheme? Find(string? name)
        => string.IsNullOrWhiteSpace(name)
            ? null
            : Themes.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
