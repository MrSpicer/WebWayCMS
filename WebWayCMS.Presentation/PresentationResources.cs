using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Presentation.Resources.PresentationResources")]

namespace WebWayCMS.Presentation;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Presentation (<c>Resources/PresentationResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;PresentationResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class PresentationResources;
