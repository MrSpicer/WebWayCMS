using WebWayCMS.Cookies;

namespace WebWayCMS.Consent.Models;

/// <summary>What the cookie-list view needs: the declared cookies, the policy version and the JSON configuration.</summary>
public sealed record CookieListViewModel(IReadOnlyList<CookieDeclaration> Cookies, string Version, string ConfigJson);
