namespace WebWayCMS.Cookies;

/// <summary>The cookie registry: every declared first-party cookie, ordered by category and name.</summary>
public interface ICookieRegistry
{
    IReadOnlyList<CookieDeclaration> Cookies { get; }
}
