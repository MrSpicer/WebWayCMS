using System.Globalization;
using System.Reflection;

using Microsoft.Extensions.Localization;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// The <see cref="IStringLocalizer"/> MVC's DataAnnotations localization asks for a model's <c>[Display]</c> names
/// and explicit <c>ErrorMessage</c>s: the model assembly's shared resource first, then any package's
/// (<see cref="ICmsTextLocalizer.FindMessage"/> for a plain text, <see cref="ICmsTextLocalizer.FindName"/> for a
/// format the caller fills), else the English text.
/// </summary>
public sealed class CmsStringLocalizer : IStringLocalizer
{
    private readonly Assembly _assembly;
    private readonly ICmsTextLocalizer _text;

    public CmsStringLocalizer(Assembly assembly, ICmsTextLocalizer text)
    {
        _assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
        _text = text ?? throw new ArgumentNullException(nameof(text));
    }

    public LocalizedString this[string name]
    {
        get
        {
            var value = _text.Find(_assembly, name) ?? _text.FindMessage(name);
            return new LocalizedString(name, value ?? name, value is null);
        }
    }

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var value = _text.Find(_assembly, name) ?? _text.FindName(name);
            return new LocalizedString(name, string.Format(CultureInfo.CurrentCulture, value ?? name, arguments), value is null);
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
}
