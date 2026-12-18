using System.Globalization;

using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Localization;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// The <c>Localizer</c> a package's views inject (<c>@inject CmsViewLocalizer&lt;AdminResources&gt; Localizer</c>).
/// A text is looked up in the host's per-view resource first (MVC's <see cref="IViewLocalizer"/>, so a host's
/// overrides keep working), then in the package's shared resource (the assembly of <typeparamref name="TPackage"/>,
/// see <see cref="CmsStringsAttribute"/>), and otherwise shown in English. Format arguments are HTML-encoded.
/// </summary>
/// <typeparam name="TPackage">Any type of the package whose shared resource backs the views.</typeparam>
public sealed class CmsViewLocalizer<TPackage> : IViewLocalizer, IViewContextAware
{
    private readonly IViewLocalizer _view;
    private readonly ICmsTextLocalizer _text;

    public CmsViewLocalizer(IViewLocalizer view, ICmsTextLocalizer text)
    {
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _text = text ?? throw new ArgumentNullException(nameof(text));
    }

    public LocalizedHtmlString this[string name]
    {
        get
        {
            var hostText = _view[name];
            return hostText.IsResourceNotFound ? Package(name, []) : hostText;
        }
    }

    public LocalizedHtmlString this[string name, params object[] arguments]
    {
        get
        {
            var hostText = _view[name, arguments];
            return hostText.IsResourceNotFound ? Package(name, arguments) : hostText;
        }
    }

    public LocalizedString GetString(string name)
    {
        var hostText = _view.GetString(name);
        return hostText.ResourceNotFound ? PackageString(name, []) : hostText;
    }

    public LocalizedString GetString(string name, params object[] arguments)
    {
        var hostText = _view.GetString(name, arguments);
        return hostText.ResourceNotFound ? PackageString(name, arguments) : hostText;
    }

    /// <summary>A name declared in code (content type, widget, page type, form component), translated through
    /// <see cref="ICmsTextLocalizer.FindName"/>; a name an admin changed is shown as typed.</summary>
    public string Name(string? name) => _text.FindName(name) ?? name ?? string.Empty;

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
        _view.GetAllStrings(includeParentCultures);

    public void Contextualize(ViewContext viewContext)
    {
        if (_view is IViewContextAware aware)
            aware.Contextualize(viewContext);
    }

    private LocalizedHtmlString Package(string name, object[] arguments)
    {
        var value = _text.Find(typeof(TPackage).Assembly, name);
        return new LocalizedHtmlString(name, value ?? name, value is null, arguments);
    }

    private LocalizedString PackageString(string name, object[] arguments)
    {
        var value = _text.Find(typeof(TPackage).Assembly, name);
        if (value is null && arguments.Length == 0)
        {
            // A built message (a flash, an error, a change note): any package's translation, placeholders filled.
            var message = _text.FindMessage(name);
            return new LocalizedString(name, message ?? name, message is null);
        }

        var format = value ?? name;
        var text = arguments.Length == 0
            ? format
            : string.Format(CultureInfo.CurrentCulture, format, arguments);
        return new LocalizedString(name, text, value is null);
    }
}
