namespace WebWayCMS.Admin.Navigation;

/// <summary>A link a module adds to the admin navbar's Advanced menu.</summary>
/// <param name="Url">The screen's path (<c>/wadmin/apitokens</c>).</param>
/// <param name="Text">The English text; its translation comes from any package's resource.</param>
public sealed record AdminNavLink(string Url, string Text);
