using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Media.Resources.MediaResources")]

namespace WebWayCMS.Media;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Media (<c>Resources/MediaResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;MediaResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class MediaResources;
