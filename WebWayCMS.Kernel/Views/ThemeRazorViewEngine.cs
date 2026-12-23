using System.Diagnostics;

using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using WebWayCMS.Services.Themes;

namespace WebWayCMS.Views;

internal sealed class ThemeRazorViewEngine : RazorViewEngine, IRazorViewEngine
{
    private readonly IThemeContext _themes;

    public ThemeRazorViewEngine(
        IRazorPageFactoryProvider pageFactory,
        IRazorPageActivator pageActivator,
        System.Text.Encodings.Web.HtmlEncoder htmlEncoder,
        IOptions<RazorViewEngineOptions> optionsAccessor,
        ILoggerFactory loggerFactory,
        DiagnosticListener diagnosticListener,
        IThemeContext themes)
        : base(pageFactory, pageActivator, htmlEncoder, optionsAccessor, loggerFactory, diagnosticListener)
    {
        _themes = themes ?? throw new ArgumentNullException(nameof(themes));
    }

    public new ViewEngineResult GetView(string? executingFilePath, string viewPath, bool isMainPage)
    {
        if (ThemePath(viewPath) is { } themed)
        {
            var result = base.GetView(executingFilePath, themed, isMainPage);
            if (result.Success)
                return result;
        }

        return base.GetView(executingFilePath, viewPath, isMainPage);
    }

    public new RazorPageResult GetPage(string executingFilePath, string pagePath)
    {
        if (ThemePath(pagePath) is { } themed)
        {
            var result = base.GetPage(executingFilePath, themed);
            if (result.Page != null)
                return result;
        }

        return base.GetPage(executingFilePath, pagePath);
    }

    private string? ThemePath(string? path) => ThemedPath(path, _themes.Current);

    internal static string? ThemedPath(string? path, string? theme)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(theme))
            return null;

        var normalized = path.StartsWith("~/", StringComparison.Ordinal) ? path[1..] : path;
        if (!normalized.StartsWith("/Views/", StringComparison.OrdinalIgnoreCase))
            return null;
        return $"/Themes/{theme}{normalized}";
    }
}
