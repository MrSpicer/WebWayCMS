namespace WebWayCMS.Services.Themes;

public interface IThemeContext
{
    string? Current { get; }

    /// <summary>True while a page's own theme is open (the zone editor, a page form, slot discovery), rather than the request's side theme.</summary>
    bool IsPageSpecific { get; }

    IDisposable Use(string? theme);

    /// <summary>Opens a page's theme: pickers use only this theme instead of offering both active site themes.</summary>
    IDisposable UseForPage(string? theme);
}
