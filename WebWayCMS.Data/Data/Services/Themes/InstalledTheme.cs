namespace WebWayCMS.Data.Services.Themes;

public sealed record InstalledTheme(ThemeManifest Manifest, string AssemblyName)
{
    public string Name => Manifest.Name;

    public string Title => string.IsNullOrWhiteSpace(Manifest.Title) ? Manifest.Name : Manifest.Title!;

    public bool SupportsPublic => Manifest.Supports.Contains("public", StringComparer.OrdinalIgnoreCase);

    public bool SupportsAdmin => Manifest.Supports.Contains("admin", StringComparer.OrdinalIgnoreCase);
}
