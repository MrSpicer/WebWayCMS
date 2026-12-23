namespace WebWayCMS.Services.Themes;

public sealed class ThemeContext : IThemeContext
{
    private static readonly AsyncLocal<string?> CurrentTheme = new();

    public static string? Ambient => CurrentTheme.Value;

    public string? Current => CurrentTheme.Value;

    public IDisposable Use(string? theme)
    {
        var previous = CurrentTheme.Value;
        CurrentTheme.Value = string.IsNullOrWhiteSpace(theme) ? null : theme;
        return new Lease(previous);
    }

    private sealed class Lease(string? previous) : IDisposable
    {
        public void Dispose() => CurrentTheme.Value = previous;
    }
}
