namespace WebWayCMS.Accounts.Navigation;

/// <summary>
/// A link a module adds to the account pages' side menu, to its own page in <c>Areas/Identity/Pages/Account/Manage</c>.
/// </summary>
/// <param name="Page">The page's name, without path (<c>ApiTokens</c>).</param>
/// <param name="Text">The English text; its translation comes from any package's resource.</param>
/// <param name="Permission">Only users this named permission is allowed to on the current site see it; everyone when null.</param>
public sealed record AccountNavLink(string Page, string Text, string? Permission = null);
