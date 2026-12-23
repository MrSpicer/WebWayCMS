using System.Collections.Concurrent;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Razor.Compilation;

using WebWayCMS.Attributes;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Services;

/// <summary>
/// Service for discovering available views for ViewComponents and controllers.
/// Combines two sources so the result is correct in both debug and Release/Docker builds:
/// compiled Razor views registered as application parts (the only source available when views
/// are compiled into assemblies and no .cshtml files exist on disk), and a filesystem scan of
/// the standard ASP.NET view locations (so freshly-added .cshtml files appear in development
/// without a rebuild).
///
/// The active theme (<see cref="IThemeContext"/>) adds its files ahead of the host's, and its caches are
/// keyed by theme so a discovery hit and the view rendered for it always come from the same theme.
/// Widget view files are named <c>{mode}.{variant}.cshtml</c> (mode lowercase, e.g.
/// <c>view.TwoColumnEqual.cshtml</c>, <c>edit.default.cshtml</c>). Un-prefixed files are ignored:
/// they are either host-internal states or pre-render-mode leftovers.
///
/// Component views are discovered only where the Razor view engine looks for a (non-area) view
/// component's views — <c>/Views/Shared/Components/{name}/</c> in a compiled application part or
/// under the content root, or the active theme's <c>/Themes/{theme}/Views/Shared/Components/{name}/</c> —
/// because widget rendering trusts a discovery hit and renders it with no further fallback. A view under
/// <c>Areas/*</c> or a sibling folder would be reported but could never load.
/// </summary>
public sealed class ViewDiscoveryService : IViewDiscoveryService
{
    private readonly IWebHostEnvironment _env;
    private readonly ApplicationPartManager _apm;
    private readonly IThemeContext _themes;
    private readonly Serilog.ILogger _logger = Serilog.Log.ForContext<ViewDiscoveryService>();

    // Widget view resolution calls TryResolveView several times per widget render, and a page
    // renders many widgets, so without this every call would rescan the disk and the compiled
    // views. Concurrent because the production registration shares one instance across requests.
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> _componentViewCache = new(StringComparer.OrdinalIgnoreCase);

    // Layouts are per theme too: the same shared instance serves every site's request.
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _layoutCache = new(StringComparer.OrdinalIgnoreCase);

    public ViewDiscoveryService(IWebHostEnvironment env, ApplicationPartManager apm, IThemeContext? themes = null)
    {
        _env = env ?? throw new ArgumentNullException(nameof(env));
        _apm = apm ?? throw new ArgumentNullException(nameof(apm));
        _themes = themes ?? new ThemeContext();
    }

    /// <summary>
    /// Gets the variant names of the views available to the specified ViewComponent for the
    /// specified render mode, unioned from compiled application parts (for Release/Docker) and the
    /// filesystem (for development). Only files named <c>{mode}.{variant}.cshtml</c> are listed;
    /// the returned names are the variant portion with the mode prefix stripped (case-insensitive
    /// match, so <c>view.TwoColumnEqual</c> lists as <c>TwoColumnEqual</c>). Un-prefixed files and
    /// <c>_</c> partials are ignored.
    /// </summary>
    public IReadOnlyList<string> GetAvailableViews(string componentName, WidgetRenderMode mode)
    {
        if (string.IsNullOrWhiteSpace(componentName))
        {
            return Array.Empty<string>();
        }

        var prefix = mode.ToFilePrefix() + ".";
        var variants = DiscoverViewFileNames(componentName)
            .Values
            .Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(name => name[prefix.Length..])
            .Where(variant => variant.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(v => v, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _logger.Debug("Discovered {Count} {Mode} views for ViewComponent '{ComponentName}': {Views}",
            variants.Count, mode, componentName, string.Join(", ", variants));

        return variants;
    }

    /// <summary>
    /// Resolves a (component, mode, variant) triple to the actual view file name to render (e.g.
    /// <c>view.TwoColumnEqual</c>), matching case-insensitively against the discovered file names.
    /// Case-insensitive matching returns the real casing on disk, which protects against
    /// case-sensitive Linux filesystem lookups when views are runtime-compiled. Returns false when
    /// no view file with that exact mode+variant exists (falling back between variants is the
    /// caller's job, see <c>IWidgetViewResolver</c>).
    /// </summary>
    public bool TryResolveView(string componentName, WidgetRenderMode mode, string? variant, out string? viewName)
        => TryResolveByPrefix(componentName, mode.ToFilePrefix(), variant, out viewName);

    /// <summary>
    /// The form component counterpart of the widget overload: resolves e.g.
    /// <c>adminwrite.default</c> for a form field (falling back between modes is the caller's job,
    /// see <c>IFormFieldViewResolver</c>).
    /// </summary>
    public bool TryResolveView(string componentName, FormFieldRenderMode mode, string? variant, out string? viewName)
        => TryResolveByPrefix(componentName, mode.ToFilePrefix(), variant, out viewName);

    private bool TryResolveByPrefix(string componentName, string prefix, string? variant, out string? viewName)
    {
        viewName = null;
        if (string.IsNullOrWhiteSpace(componentName))
            return false;

        var normalizedVariant = string.IsNullOrWhiteSpace(variant) || string.Equals(variant, "default", StringComparison.OrdinalIgnoreCase)
            ? "default"
            : variant;

        var target = prefix + "." + normalizedVariant;
        return DiscoverViewFileNames(componentName).TryGetValue(target, out viewName);
    }

    public IReadOnlyList<string> GetControllerViews(string controllerName)
    {
        if (string.IsNullOrWhiteSpace(controllerName))
            return Array.Empty<string>();

        var theme = CurrentTheme();
        var views = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var contentRoot = _env.ContentRootPath;

        // Compiled views from application parts (works in Release/Docker where no files exist on disk)
        AddCompiledControllerViews(controllerName, theme, views);

        ScanControllerDirectory(Path.Combine(contentRoot, "Views", controllerName), views);
        if (theme.Length > 0)
            ScanControllerDirectory(Path.Combine(contentRoot, "Themes", theme, "Views", controllerName), views);

        var parentDir = Directory.GetParent(contentRoot);
        if (parentDir != null)
        {
            foreach (var siblingDir in Directory.GetDirectories(parentDir.FullName))
            {
                if (siblingDir.Equals(contentRoot, StringComparison.OrdinalIgnoreCase))
                    continue;
                ScanControllerDirectory(Path.Combine(siblingDir, "Views", controllerName), views);
            }
        }

        var result = views.OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
        _logger.Debug("Discovered {Count} controller views for '{ControllerName}': {Views}",
            result.Count, controllerName, string.Join(", ", result));
        return result;
    }

    /// <summary>The prefix every layout file name a page layout can name starts with.</summary>
    public const string LayoutFilePrefix = "_Layout";

    public IReadOnlyList<string> GetLayouts() => _layoutCache.GetOrAdd(CurrentTheme(), ScanLayouts);

    private string CurrentTheme() => _themes.Current ?? string.Empty;

    private List<string> ScanLayouts(string theme)
    {
        var layouts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Host files first, so a host's casing wins over a package file of the same name.
        ScanLayoutDirectory(Path.Combine(_env.ContentRootPath, "Views", "Shared"), layouts);
        if (theme.Length > 0)
            ScanLayoutDirectory(Path.Combine(_env.ContentRootPath, "Themes", theme, "Views", "Shared"), layouts);

        foreach (var segments in EnumerateCompiledViewSegments())
        {
            if (segments.Length == 3 && Matches(segments, 0, "Views", "Shared"))
                AddLayoutName(segments[2], layouts);
            else if (theme.Length > 0 && segments.Length == 5
                     && Matches(segments, 0, "Themes", theme, "Views", "Shared"))
                AddLayoutName(segments[4], layouts);
        }

        return layouts.Values.OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void ScanLayoutDirectory(string directory, Dictionary<string, string> layouts)
    {
        if (!Directory.Exists(directory))
            return;
        try
        {
            foreach (var file in Directory.GetFiles(directory, LayoutFilePrefix + "*.cshtml", SearchOption.TopDirectoryOnly))
                AddLayoutName(Path.GetFileName(file), layouts);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Error scanning directory {Directory} for layouts", directory);
        }
    }

    private static void AddLayoutName(string fileSegment, Dictionary<string, string> layouts)
    {
        if (!fileSegment.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase))
            return;

        var name = Path.GetFileNameWithoutExtension(fileSegment);
        if (name.StartsWith(LayoutFilePrefix, StringComparison.OrdinalIgnoreCase))
            layouts.TryAdd(name, name);
    }

    private void ScanControllerDirectory(string directoryPath, HashSet<string> views)
    {
        if (!Directory.Exists(directoryPath))
        {
            return;
        }

        try
        {
            foreach (var file in Directory.GetFiles(directoryPath, "*.cshtml", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileNameWithoutExtension(file);

                // Skip files that start with underscore (partials/layouts)
                if (!fileName.StartsWith("_"))
                {
                    views.Add(fileName);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Error scanning directory {Directory} for controller views", directoryPath);
        }
    }

    /// <summary>
    /// Discovers every view file name (without .cshtml) in the component's view locations, unioning
    /// compiled application parts (for Release/Docker) and the content root on disk (for development
    /// with runtime compilation). Only <c>/Views/Shared/Components/{componentName}/</c> and the active
    /// theme's <c>/Themes/{theme}/Views/Shared/Components/{componentName}/</c> are searched.
    /// The result is keyed case-insensitively and maps a normalized name to the real casing on disk.
    /// Partials/layouts (names starting with '_') are excluded.
    /// </summary>
    private IReadOnlyDictionary<string, string> DiscoverViewFileNames(string componentName)
    {
        var theme = CurrentTheme();
        return _componentViewCache.GetOrAdd($"{theme}|{componentName}", _ => ScanComponentViews(componentName, theme));
    }

    private IReadOnlyDictionary<string, string> ScanComponentViews(string componentName, string theme)
    {
        var views = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var segments in EnumerateCompiledViewSegments())
        {
            if (segments.Length == 5 && Matches(segments, 0, "Views", "Shared", "Components", componentName))
                AddViewName(segments[4], views);
            else if (theme.Length > 0 && segments.Length == 7
                     && Matches(segments, 0, "Themes", theme, "Views", "Shared", "Components", componentName))
                AddViewName(segments[6], views);
        }

        ScanDirectory(Path.Combine(_env.ContentRootPath, "Views", "Shared", "Components", componentName), views);
        if (theme.Length > 0)
            ScanDirectory(Path.Combine(_env.ContentRootPath, "Themes", theme, "Views", "Shared", "Components", componentName), views);

        return views;
    }

    /// <summary>
    /// Adds compiled view names for a controller by inspecting the relative paths of all compiled
    /// Razor views registered as application parts. Matches <c>Views/{controllerName}/{viewName}.cshtml</c>
    /// or the active theme's <c>Themes/{theme}/Views/{controllerName}/{viewName}.cshtml</c>; an area path is
    /// never a page controller's view. Partials/layouts (names starting with '_') are skipped.
    /// </summary>
    private void AddCompiledControllerViews(string controllerName, string theme, HashSet<string> views)
    {
        foreach (var segments in EnumerateCompiledViewSegments())
        {
            if (segments.Length == 3 && Matches(segments, 0, "Views", controllerName))
                AddViewName(segments[2], views);
            else if (theme.Length > 0 && segments.Length == 5
                     && Matches(segments, 0, "Themes", theme, "Views", controllerName))
                AddViewName(segments[4], views);
        }
    }

    /// <summary>
    /// Adds a controller view name to a set, skipping partials/layouts whose names start with '_'.
    /// </summary>
    private static void AddViewName(string fileSegment, HashSet<string> views)
    {
        var fileName = Path.GetFileNameWithoutExtension(fileSegment);
        if (!fileName.StartsWith('_'))
            views.Add(fileName);
    }

    /// <summary>True when the segments at <paramref name="offset"/> equal <paramref name="expected"/> case-insensitively.</summary>
    private static bool Matches(string[] segments, int offset, params string[] expected)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            if (!segments[offset + i].Equals(expected[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Enumerates the path segments of every compiled Razor view registered with the application
    /// part manager (e.g. "/Views/Home/Index.cshtml" -> ["Views", "Home", "Index.cshtml"]).
    /// </summary>
    private IEnumerable<string[]> EnumerateCompiledViewSegments()
    {
        var feature = new ViewsFeature();
        _apm.PopulateFeature(feature);

        foreach (var descriptor in feature.ViewDescriptors)
        {
            yield return descriptor.RelativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        }
    }

    /// <summary>
    /// Adds the view name from a "{viewName}.cshtml" file segment to the set, skipping partials and
    /// layouts whose names start with '_'.
    /// </summary>
    private static void AddViewName(string fileSegment, Dictionary<string, string> views)
    {
        var fileName = Path.GetFileNameWithoutExtension(fileSegment);
        if (fileName.StartsWith('_'))
            return;

        // Case-insensitive key, value keeps the real casing for disk lookup.
        views.TryAdd(fileName, fileName);
    }

    private void ScanDirectory(string directoryPath, Dictionary<string, string> views)
    {
        if (!Directory.Exists(directoryPath))
        {
            return;
        }

        try
        {
            foreach (var file in Directory.GetFiles(directoryPath, "*.cshtml", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileNameWithoutExtension(file);

                // Skip files that start with underscore (partials/layouts)
                if (!fileName.StartsWith("_"))
                {
                    views.TryAdd(fileName, fileName);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Error scanning directory {Directory} for ViewComponent views", directoryPath);
        }
    }
}
