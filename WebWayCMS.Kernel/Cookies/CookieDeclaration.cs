namespace WebWayCMS.Cookies;

/// <summary>One first-party cookie a module or host sets: what it is called, why, how long it lasts and its category.</summary>
/// <param name="Name">The cookie name; a trailing <c>*</c> matches names with that prefix (framework-generated cookies).</param>
/// <param name="Purpose">The English purpose text (a key in the consent resource for built-in cookies).</param>
/// <param name="Lifetime">How long the cookie lasts; null is a browser-session cookie.</param>
/// <param name="Category">Its consent category.</param>
public sealed record CookieDeclaration(string Name, string Purpose, TimeSpan? Lifetime, CookieCategory Category);
