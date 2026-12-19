using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.PageHistory.Resources.PageHistoryResources")]

namespace WebWayCMS.PageHistory;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.PageHistory (<c>Resources/PageHistoryResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;PageHistoryResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class PageHistoryResources;
