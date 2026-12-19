using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Accounts.Resources.AccountsResources")]

namespace WebWayCMS.Accounts;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Accounts (<c>Resources/AccountsResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;AccountsResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class AccountsResources;
