using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Scheduling.Resources.SchedulingResources")]

namespace WebWayCMS.Scheduling;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Scheduling (<c>Resources/SchedulingResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;SchedulingResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class SchedulingResources;
