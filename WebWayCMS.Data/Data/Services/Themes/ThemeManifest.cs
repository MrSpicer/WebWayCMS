namespace WebWayCMS.Data.Services.Themes;

public sealed class ThemeManifest
{
    public string Name { get; set; } = string.Empty;

    public string? Title { get; set; }

    public List<string> Supports { get; set; } = new();

    public ThemeAssets? Admin { get; set; }

    public ThemeAssets? Account { get; set; }

    public Dictionary<string, List<string>> ExternalOrigins { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Parent { get; set; }

    public sealed class ThemeAssets
    {
        public List<string> Styles { get; set; } = new();
    }
}
