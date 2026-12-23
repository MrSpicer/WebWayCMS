using System.Reflection;
using System.Text.Json;

using Microsoft.AspNetCore.Razor.Hosting;

using WebWayCMS.Data.Services.Themes;

namespace WebWayCMS.Startup;

internal static class ThemeManifestReader
{
    internal const string ManifestFileName = "theme.json";
    internal const int NameMaxLength = 64;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    internal static InstalledTheme Read(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var resource = FindManifestResource(assembly.GetManifestResourceNames(), assembly.GetName().Name!);
        ThemeManifest manifest;
        using (var stream = assembly.GetManifestResourceStream(resource)!)
            manifest = ReadManifest(stream);

        ValidateCompiledItems(manifest.Name, new RazorCompiledItemLoader().LoadItems(assembly));
        return new InstalledTheme(manifest, assembly.GetName().Name!);
    }


    internal static string FindManifestResource(IEnumerable<string> resourceNames, string assemblyName)
    {
        var resources = resourceNames
            .Where(name => name.Equals(ManifestFileName, StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("." + ManifestFileName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (resources.Count == 0)
            throw new InvalidOperationException($"Theme assembly '{assemblyName}' has no embedded {ManifestFileName}.");
        if (resources.Count > 1)
            throw new InvalidOperationException($"Theme assembly '{assemblyName}' has more than one embedded {ManifestFileName}.");
        return resources[0];
    }

    internal static ThemeManifest ReadManifest(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ThemeManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ThemeManifest>(stream, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"The theme manifest is not valid JSON: {ex.Message}", ex);
        }

        if (manifest == null)
            throw new InvalidOperationException("The theme manifest is empty.");
        ValidateManifest(manifest);
        return manifest;
    }

    internal static ThemeManifest ParseManifest(string json)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        return ReadManifest(stream);
    }

    internal static void ValidateManifest(ThemeManifest manifest)
    {
        if (!IsSafeName(manifest.Name))
            throw new InvalidOperationException(
                $"The theme name '{manifest.Name}' is invalid: it must be a single safe path segment of at most {NameMaxLength} characters.");

        if (string.IsNullOrWhiteSpace(manifest.Title))
            manifest.Title = manifest.Name;
        if (manifest.Title.Length > 256)
            throw new InvalidOperationException("The theme title is too long.");

        if (manifest.Supports.Count == 0)
            throw new InvalidOperationException($"Theme '{manifest.Name}' declares no supports; use public and/or admin.");
        var supports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var support in manifest.Supports)
        {
            if (!support.Equals("public", StringComparison.OrdinalIgnoreCase)
                && !support.Equals("admin", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Theme '{manifest.Name}' has an unknown support '{support}'.");
            if (!supports.Add(support))
                throw new InvalidOperationException($"Theme '{manifest.Name}' lists support '{support}' more than once.");
        }
        manifest.Supports = supports.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();

        ValidateStyles(manifest.Name, "admin", manifest.Admin?.Styles);
        ValidateStyles(manifest.Name, "account", manifest.Account?.Styles);

        foreach (var (directive, origins) in manifest.ExternalOrigins)
        {
            if (string.IsNullOrWhiteSpace(directive))
                throw new InvalidOperationException($"Theme '{manifest.Name}' has an external origin with no directive.");
            if (origins.Any(string.IsNullOrWhiteSpace))
                throw new InvalidOperationException($"Theme '{manifest.Name}' has an empty external origin for '{directive}'.");
        }
    }

    internal static void ValidateCompiledItems(string themeName, IReadOnlyList<RazorCompiledItem> items)
    {
        var prefix = $"/Themes/{themeName}/";
        foreach (var item in items)
        {
            if (!item.Identifier.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"Theme '{themeName}' contains compiled view '{item.Identifier}', which is outside {prefix}.");
        }

        var identifiers = items.Select(i => i.Identifier).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var required in new[] { "Views/_ViewStart.cshtml", "Views/_ViewImports.cshtml" })
        {
            if (!identifiers.Contains(prefix + required))
                throw new InvalidOperationException(
                    $"Theme '{themeName}' is missing required view {prefix}{required}.");
        }
    }

    private static void ValidateStyles(string themeName, string section, IEnumerable<string>? styles)
    {
        if (styles == null)
            return;
        foreach (var style in styles)
        {
            if (string.IsNullOrWhiteSpace(style)
                || style.StartsWith('/') || style.StartsWith('~') || style.StartsWith('\\')
                || style.Split('/', '\\').Any(s => s.Length == 0 || s == "..")
                || style.Contains('\\'))
                throw new InvalidOperationException($"Theme '{themeName}' has an invalid {section} style path '{style}'.");
        }
    }

    private static bool IsSafeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > NameMaxLength || name != name.Trim())
            return false;
        if (name is "." or "..")
            return false;
        return name.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-') && char.IsLetterOrDigit(name[0]);
    }
}
