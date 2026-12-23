namespace WebWayCMS.Data.Services.Themes;

public interface IThemeCatalog
{
    IReadOnlyList<InstalledTheme> Themes { get; }

    InstalledTheme? Find(string? name);
}
