using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Resources;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// <see cref="ICmsTextLocalizer"/> over one <see cref="ResourceManager"/> per assembly, independent of the host's
/// <c>LocalizationOptions.ResourcesPath</c>. The resource manager walks the culture's parents, so a regional tag
/// (<c>fr-CA</c>) gets the language's translation (<c>fr</c>) and <c>zh-hans</c> gets <c>zh-Hans</c>. The invariant
/// culture is English: nothing is looked up.
/// </summary>
public sealed class CmsTextLocalizer : ICmsTextLocalizer
{
    /// <summary>The longest text <see cref="FindMessage"/> matches against placeholder keys.</summary>
    public const int MaxMessageLength = 1000;

    /// <summary>The instance the CMS registers, for code that builds admin text outside DI (a static helper); under
    /// the neutral culture (MCP, background work) it answers English.</summary>
    public static CmsTextLocalizer Shared { get; } = new();

    private readonly ConcurrentDictionary<Assembly, ResourceManager?> _managers = new();
    private readonly Lazy<IReadOnlyList<Assembly>> _nameAssemblies;
    private readonly ConcurrentDictionary<string, IReadOnlyList<MessageTemplate>> _templates = new(StringComparer.Ordinal);

    public CmsTextLocalizer()
        : this(() => AppDomain.CurrentDomain.GetAssemblies())
    {
    }

    /// <param name="assemblies">The assemblies to search for names, read once on the first name lookup (by then the
    /// host's and the packages' assemblies are loaded, since the registries scanned them at boot).</param>
    public CmsTextLocalizer(Func<IEnumerable<Assembly>> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        _nameAssemblies = new Lazy<IReadOnlyList<Assembly>>(() => assemblies()
            .Where(a => !a.IsDynamic && a.GetCustomAttribute<CmsStringsAttribute>() != null)
            .OrderBy(a => a.FullName, StringComparer.Ordinal)
            .ToList());
    }

    public string? Find(Assembly assembly, string text)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        if (string.IsNullOrEmpty(text))
            return null;

        var culture = CultureInfo.CurrentUICulture;
        if (string.IsNullOrEmpty(culture.Name))
            return null;

        var manager = _managers.GetOrAdd(assembly, CreateManager);
        if (manager is null)
            return null;

        try
        {
            var value = manager.GetString(text, culture);
            if (string.IsNullOrEmpty(value))
                return null;
            // The lookup ignores case, so a lowercase text ("password") can find its capitalized key: keep its case.
            return char.IsLower(text[0]) && char.IsUpper(value[0])
                ? char.ToLower(value[0], culture) + value[1..]
                : value;
        }
        catch (MissingManifestResourceException)
        {
            // The attribute names a resource that was not compiled into the assembly: show the English text.
            return null;
        }
    }

    public string Get(Assembly assembly, string text) => Find(assembly, text) ?? text;

    public string? FindName(string? name)
    {
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(CultureInfo.CurrentUICulture.Name))
            return null;

        foreach (var assembly in _nameAssemblies.Value)
        {
            if (Find(assembly, name) is { } value)
                return value;
        }

        return null;
    }

    public string? FindMessage(string? message)
    {
        if (FindName(message) is { } exact)
            return exact;
        // A long text is no message (and keeps the placeholder patterns cheap).
        var culture = CultureInfo.CurrentUICulture;
        if (string.IsNullOrEmpty(message) || message.Length > MaxMessageLength || string.IsNullOrEmpty(culture.Name))
            return null;

        foreach (var template in _templates.GetOrAdd(culture.Name, _ => LoadTemplates(culture)))
        {
            var match = template.Pattern.Match(message);
            if (!match.Success)
                continue;

            var values = new object?[template.ArgumentCount];
            for (var i = 0; i < values.Length; i++)
            {
                var captured = match.Groups["p" + i.ToString(CultureInfo.InvariantCulture)].Value;
                values[i] = FindName(captured) ?? captured;
            }

            return string.Format(culture, template.Translation, values);
        }

        return null;
    }

    /// <summary>Every placeholder key of every package resource in <paramref name="culture"/>, longest first so the
    /// most specific template wins.</summary>
    private List<MessageTemplate> LoadTemplates(CultureInfo culture)
    {
        var templates = new List<MessageTemplate>();
        foreach (var assembly in _nameAssemblies.Value)
        {
            var manager = _managers.GetOrAdd(assembly, CreateManager)!;
            ResourceSet? set;
            try
            {
                set = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: true);
            }
            catch (MissingManifestResourceException)
            {
                continue;
            }

            foreach (System.Collections.DictionaryEntry entry in set!)
            {
                var value = entry.Value as string;
                if (!string.IsNullOrEmpty(value) && MessageTemplate.TryCreate((string)entry.Key, value) is { } template)
                    templates.Add(template);
            }
        }

        return templates.OrderByDescending(t => t.Key.Length).ThenBy(t => t.Key, StringComparer.Ordinal).ToList();
    }

    private static ResourceManager? CreateManager(Assembly assembly)
    {
        var attribute = assembly.GetCustomAttribute<CmsStringsAttribute>();
        // Case-insensitive: the resource compiler keeps one of two keys that differ only in case, so "Personal data"
        // and "Personal Data" share one entry.
        return attribute is null ? null : new ResourceManager(attribute.BaseName, assembly) { IgnoreCase = true };
    }
}
