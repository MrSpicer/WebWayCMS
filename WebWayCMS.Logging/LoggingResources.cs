using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Logging.Resources.LoggingResources")]

namespace WebWayCMS.Logging;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Logging (<c>Resources/LoggingResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;LoggingResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class LoggingResources;
