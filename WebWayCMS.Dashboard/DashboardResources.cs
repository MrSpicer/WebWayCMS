using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Dashboard.Resources.DashboardResources")]

namespace WebWayCMS.Dashboard;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Dashboard (<c>Resources/DashboardResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;DashboardResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class DashboardResources;
