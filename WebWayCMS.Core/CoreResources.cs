using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Forms.Localization;

[assembly: CmsStrings("WebWayCMS.Core.Resources.CoreResources")]

namespace WebWayCMS.Core;

/// <summary>
/// Marker for the shared string resource of WebWayCMS.Core (<c>Resources/CoreResources.{culture}.resx</c>,
/// keyed by the English text): the translations of the form field texts and messages this assembly declares.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "A marker with no code.")]
public sealed class CoreResources;
