namespace WebWayCMS.Cookies;

/// <summary>The consent categories a first-party cookie belongs to. Necessary cookies need no consent.</summary>
public enum CookieCategory
{
    Necessary = 0,
    Preferences = 1,
    Statistics = 2,
    Marketing = 3,
}
