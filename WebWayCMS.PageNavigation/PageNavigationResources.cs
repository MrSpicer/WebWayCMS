using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.PageNavigation.Resources.PageNavigationResources")]

namespace WebWayCMS.PageNavigation;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.PageNavigation (<c>Resources/PageNavigationResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;PageNavigationResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class PageNavigationResources;
