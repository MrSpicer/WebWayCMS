namespace WebWayCMS.Services.Themes;

public interface IThemeContext
{
    string? Current { get; }

    IDisposable Use(string? theme);
}
