namespace WebWayCMS.Services.Themes;

public sealed class ThemeContext : IThemeContext
{
    private static readonly AsyncLocal<Selection?> CurrentTheme = new();

    public static string? Ambient => CurrentTheme.Value?.Theme;

    public string? Current => CurrentTheme.Value?.Theme;

    public bool IsPageSpecific => CurrentTheme.Value?.PageSpecific == true;

    public IDisposable Use(string? theme) => Open(theme, pageSpecific: false);

    public IDisposable UseForPage(string? theme) => Open(theme, pageSpecific: true);

    private static Lease Open(string? theme, bool pageSpecific)
    {
        var previous = CurrentTheme.Value;
        CurrentTheme.Value = new Selection(string.IsNullOrWhiteSpace(theme) ? null : theme, pageSpecific);
        return new Lease(previous);
    }

    private sealed record Selection(string? Theme, bool PageSpecific);

    private sealed class Lease(Selection? previous) : IDisposable
    {
        public void Dispose() => CurrentTheme.Value = previous;
    }
}
