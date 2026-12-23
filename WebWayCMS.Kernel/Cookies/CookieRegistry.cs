namespace WebWayCMS.Cookies;

/// <inheritdoc cref="ICookieRegistry"/>
public sealed class CookieRegistry : ICookieRegistry
{
    public CookieRegistry(IEnumerable<CookieDeclaration> declarations)
    {
        ArgumentNullException.ThrowIfNull(declarations);
        // A host's declaration of the same name replaces a module's, so a host can adjust purpose or category.
        Cookies = declarations
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .OrderBy(c => c.Category)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<CookieDeclaration> Cookies { get; }
}
