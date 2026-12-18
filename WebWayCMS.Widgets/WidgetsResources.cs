using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Widgets.Resources.WidgetsResources")]

namespace WebWayCMS.Widgets;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Widgets (<c>Resources/WidgetsResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;WidgetsResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class WidgetsResources;
