using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.ContentZones.Resources.ContentZonesResources")]

namespace WebWayCMS.ContentZones;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.ContentZones (<c>Resources/ContentZonesResources.{culture}.resx</c>,
/// keyed by the English text): the translations of the form field texts and messages this assembly declares.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class ContentZonesResources;
