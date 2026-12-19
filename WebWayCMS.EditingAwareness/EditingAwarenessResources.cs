using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.EditingAwareness.Resources.EditingAwarenessResources")]

namespace WebWayCMS.EditingAwareness;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.EditingAwareness (<c>Resources/EditingAwarenessResources.{culture}.resx</c>,
/// keyed by the English text): the package's views inject <c>CmsViewLocalizer&lt;EditingAwarenessResources&gt;</c> as <c>Localizer</c>.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class EditingAwarenessResources;
